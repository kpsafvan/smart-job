using System.Net;
using System.Text;
using System.Text.Json;
using SmartRecrutee;

var passed = 0;
var failed = 0;

void Assert(bool condition, string message)
{
    if (!condition)
        throw new Exception($"Assertion failed: {message}");
}

async Task RunTest(string name, Func<string, Task> body)
{
    var tempDb = Path.Combine(Path.GetTempPath(), $"smartrecrutee_test_{Guid.NewGuid():N}.db");
    try
    {
        await body(tempDb);
        Console.WriteLine($"[PASS] {name}");
        passed++;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"[FAIL] {name}: {ex.Message}");
        failed++;
    }
    finally
    {
        try { if (File.Exists(tempDb)) File.Delete(tempDb); } catch { }
    }
}

await RunTest("Seeds default prompts and settings", dbPath =>
{
    var db = new Database(dbPath);
    var prompts = db.GetPrompts();
    Assert(prompts.Count == 2, "Expected 2 seeded prompt templates");
    var li = db.GetPromptByKey("linkedin_referral")!;
    Assert(li.MaxChars == 200, "LinkedIn prompt must enforce 200 max chars");
    var settings = db.GetSettings();
    Assert(settings.DefaultReminderDays == 3, "Default reminder days must be 3");
    return Task.CompletedTask;
});

await RunTest("Outreach sorted by company and person", dbPath =>
{
    var db = new Database(dbPath);
    db.CreateOutreach(new OutreachRequest("linkedin", "Stripe", "Zara", null, null, null, null, "Hi", null, null, null));
    db.CreateOutreach(new OutreachRequest("linkedin", "Acme", "Bob", null, null, null, null, "Hi", null, null, null));
    db.CreateOutreach(new OutreachRequest("linkedin", "Acme", "Alice", null, null, null, null, "Hi", null, null, null));

    var rows = db.GetOutreach("linkedin");
    Assert(rows.Count == 3, "Expected 3 linkedin entries");
    Assert(rows[0].Company == "Acme" && rows[0].PersonName == "Alice", "First should be Acme / Alice");
    Assert(rows[1].Company == "Acme" && rows[1].PersonName == "Bob", "Second should be Acme / Bob");
    Assert(rows[2].Company == "Stripe" && rows[2].PersonName == "Zara", "Third should be Stripe / Zara");
    return Task.CompletedTask;
});

await RunTest("3-day reminder surfaces To-Do only when due and avoids duplicate notifications", dbPath =>
{
    var db = new Database(dbPath);
    var sentAt = new DateTime(2026, 12, 10, 10, 0, 0, DateTimeKind.Utc);
    var entry = db.CreateOutreach(new OutreachRequest(
        "linkedin", "Stripe", "Priya", "SWE", "https://linkedin.com/in/priya",
        "Backend Engineer", null, "Could you refer me?", "sent", Database.UtcNowIso(sentAt), 3));

    // Before 3 days: no To-Do, no notification
    var day2 = db.ProcessDueReminders(sentAt.AddDays(2));
    Assert(day2.Count == 0, "Should not notify at day 2");
    Assert(db.GetTodos().Count == 0, "To-Do must stay hidden until 3 days are up");

    // At exactly 3 days: 1 notification + 1 To-Do + status updated
    var day3 = db.ProcessDueReminders(sentAt.AddDays(3));
    Assert(day3.Count == 1, "Should notify at day 3");
    Assert(day3[0].Company == "Stripe" && day3[0].PersonName == "Priya", "Notification details mismatch");
    var todos = db.GetTodos();
    Assert(todos.Count == 1 && todos[0].OutreachId == entry.Id, "Expected 1 linked To-Do item");
    Assert(db.GetOutreachById(entry.Id)!.Status == "follow_up_needed", "Status should update to follow_up_needed");

    // Subsequent poll: no duplicate notification or duplicate To-Do
    var day3Later = db.ProcessDueReminders(sentAt.AddDays(3).AddHours(1));
    Assert(day3Later.Count == 0, "Should not send duplicate notification");
    Assert(db.GetTodos().Count == 1, "Should not create duplicate To-Do");
    return Task.CompletedTask;
});

await RunTest("Snooze hides due To-Do until new due time; Replied closes To-Do", dbPath =>
{
    var db = new Database(dbPath);
    var sentAt = DateTime.UtcNow.AddDays(-4);
    var entry = db.CreateOutreach(new OutreachRequest(
        "email", "Datadog", "Sam", "EM", "sam@datadog.com",
        "Platform Eng", "Referral?", "Hello Sam...", "sent", Database.UtcNowIso(sentAt), 3));

    db.ProcessDueReminders(DateTime.UtcNow);
    var todos = db.GetTodos();
    Assert(todos.Count == 1, "Expected 1 due email To-Do");

    // Snooze +2 days removes from today's list
    Assert(db.SnoozeTodo(todos[0].Id, 2), "Snooze should succeed");
    Assert(db.GetTodos().Count == 0, "Snoozed follow-up should disappear from today's To-Do list");

    // Still hidden 1 day later, surfaces 2+ days later
    db.ProcessDueReminders(DateTime.UtcNow.AddDays(1));
    Assert(db.GetTodos().Count == 0, "Should stay hidden before snooze expires");
    db.ProcessDueReminders(DateTime.UtcNow.AddDays(2).AddMinutes(5));
    var resurfaced = db.GetTodos();
    Assert(resurfaced.Count == 1, "Should resurface after snooze expires");

    // Completing as replied closes todo and updates outreach
    db.CompleteTodo(resurfaced[0].Id, new TodoCompleteRequest("replied", null));
    Assert(db.GetOutreachById(entry.Id)!.Status == "replied", "Outreach should be marked replied");
    Assert(db.GetTodos().All(t => t.IsCompleted), "Todo should be completed");
    return Task.CompletedTask;
});

await RunTest("Prompt edit/reset, zero-key fallback, 200-char enforcement, and email parsing", async dbPath =>
{
    var db = new Database(dbPath);
    db.UpdatePrompt("linkedin_referral", new PromptUpdateRequest("Sys", "Ask {{person_name}} at {{company}}"));
    Assert(db.GetPromptByKey("linkedin_referral")!.UserPromptTemplate == "Ask {{person_name}} at {{company}}", "Prompt should persist");
    db.ResetPrompt("linkedin_referral");
    Assert(db.GetPromptByKey("linkedin_referral")!.UserPromptTemplate.Contains("200 characters"), "Reset should restore default");

    // Zero API key returns warning + filled prompt
    var noKeyAi = new AiService();
    var noKeyRes = await noKeyAi.GenerateAsync(
        db.GetPromptByKey("linkedin_referral")!,
        new AiGenerateRequest("linkedin_referral", "Stripe", "Alex", "SWE", "Backend", null, null),
        db.GetSettings());
    Assert(!string.IsNullOrWhiteSpace(noKeyRes.Warning), "Should warn when API key is missing");
    Assert(noKeyRes.FilledPrompt.Contains("Stripe") && noKeyRes.FilledPrompt.Contains("Alex"), "Filled prompt should substitute vars");

    // Mocked >200 char LinkedIn response triggers auto-shorten
    var calls = 0;
    var handler = new StubHttpHandler(_ =>
    {
        calls++;
        var text = calls == 1
            ? new string('a', 240)
            : "Hi Alex, I'm a backend engineer interested in Stripe's Backend role. Could you refer me? Thanks!";
        var json = JsonSerializer.Serialize(new { choices = new[] { new { message = new { content = text } } } });
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
    });
    var ai = new AiService(new HttpClient(handler));
    var settings = db.GetSettings() with { ApiKey = "sk-test" };
    var liRes = await ai.GenerateAsync(
        db.GetPromptByKey("linkedin_referral")!,
        new AiGenerateRequest("linkedin_referral", "Stripe", "Alex", "SWE", "Backend", null, null),
        settings);
    Assert(calls == 2, "Expected second shorten pass when first output > 200 chars");
    Assert(liRes.CharCount <= 200 && liRes.Warning is null, "Shortened message should be <= 200 chars");

    // Email parsing extracts Subject and Body
    var emailHandler = new StubHttpHandler(_ =>
    {
        var text = "Subject: Referral for Backend Role at Stripe\n\nHi Alex,\n\nWould love to connect!";
        var json = JsonSerializer.Serialize(new { choices = new[] { new { message = new { content = text } } } });
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
    });
    var emailAi = new AiService(new HttpClient(emailHandler));
    var emailRes = await emailAi.GenerateAsync(
        db.GetPromptByKey("email_referral")!,
        new AiGenerateRequest("email_referral", "Stripe", "Alex", "SWE", "Backend", null, null),
        settings);
    Assert(emailRes.Subject == "Referral for Backend Role at Stripe", "Email subject parsed incorrectly");
    Assert(emailRes.Body!.StartsWith("Hi Alex,"), "Email body parsed incorrectly");
});

await RunTest("Supports Anthropic Claude Messages API and Google Gemini routing", async dbPath =>
{
    var db = new Database(dbPath);
    string? claudeUri = null;
    string? claudeApiKeyHeader = null;
    string? claudeVersionHeader = null;
    string? claudeBody = null;

    var claudeHandler = new StubHttpHandler(req =>
    {
        claudeUri = req.RequestUri!.ToString();
        claudeApiKeyHeader = req.Headers.TryGetValues("x-api-key", out var k) ? k.FirstOrDefault() : null;
        claudeVersionHeader = req.Headers.TryGetValues("anthropic-version", out var v) ? v.FirstOrDefault() : null;
        claudeBody = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();

        var json = JsonSerializer.Serialize(new
        {
            content = new[] { new { type = "text", text = "Hi Alex, could you refer me for Stripe's Backend role? Thanks!" } }
        });
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
    });

    var claudeAi = new AiService(new HttpClient(claudeHandler));
    var claudeSettings = new SettingsData("", "claude", "https://api.anthropic.com/v1", "claude-sonnet-5-5", "sk-ant-test", 3);
    var claudeRes = await claudeAi.GenerateAsync(
        db.GetPromptByKey("linkedin_referral")!,
        new AiGenerateRequest("linkedin_referral", "Stripe", "Alex", "SWE", "Backend", null, null),
        claudeSettings);

    Assert(claudeUri == "https://api.anthropic.com/v1/messages", $"Expected Claude /messages endpoint, got {claudeUri}");
    Assert(claudeApiKeyHeader == "sk-ant-test", "Expected x-api-key header for Claude");
    Assert(claudeVersionHeader == "2023-06-01", "Expected anthropic-version header for Claude");
    Assert(claudeBody!.Contains("\"system\":"), "Expected top-level system field in Claude request");
    Assert(claudeRes.CharCount <= 200 && claudeRes.Output.Contains("Stripe"), "Expected parsed Claude response");

    string? geminiUri = null;
    string? geminiAuth = null;
    var geminiHandler = new StubHttpHandler(req =>
    {
        geminiUri = req.RequestUri!.ToString();
        geminiAuth = req.Headers.Authorization?.ToString();
        var json = JsonSerializer.Serialize(new
        {
            choices = new[] { new { message = new { content = "Subject: Quick Chat\n\nHi Alex, hope you're well!" } } }
        });
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
    });

    var geminiAi = new AiService(new HttpClient(geminiHandler));
    var geminiSettings = new SettingsData("", "gemini", "https://generativelanguage.googleapis.com/v1beta/openai", "gemini-2.5-flash", "AIza-test", 3);
    var geminiRes = await geminiAi.GenerateAsync(
        db.GetPromptByKey("email_referral")!,
        new AiGenerateRequest("email_referral", "Stripe", "Alex", "SWE", "Backend", null, null),
        geminiSettings);

    Assert(geminiUri == "https://generativelanguage.googleapis.com/v1beta/openai/chat/completions", $"Expected Gemini OpenAI-compatible endpoint, got {geminiUri}");
    Assert(geminiAuth == "Bearer AIza-test", "Expected Bearer auth header for Gemini");
    Assert(geminiRes.Subject == "Quick Chat", "Expected parsed email subject from Gemini");
});

Console.WriteLine($"\nSummary: {passed} passed, {failed} failed.");
return failed == 0 ? 0 : 1;

sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        => Task.FromResult(responder(request));
}
