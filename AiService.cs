using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace SmartRecrutee;

public sealed class AiService
{
    private readonly HttpClient _http;

    public AiService(HttpClient? httpClient = null)
    {
        _http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
    }

    public static string RenderTemplate(string template, AiGenerateRequest req, string myBio, int? maxChars)
    {
        var tone = string.IsNullOrWhiteSpace(req.Tone) ? "polite and concise" : req.Tone.Trim();
        var bio = string.IsNullOrWhiteSpace(myBio) ? "Not provided" : myBio.Trim();
        var role = string.IsNullOrWhiteSpace(req.PersonRole) ? "team member" : req.PersonRole.Trim();
        var job = string.IsNullOrWhiteSpace(req.JobTitle) ? "an open role" : req.JobTitle.Trim();
        var extra = string.IsNullOrWhiteSpace(req.ExtraContext) ? "None" : req.ExtraContext.Trim();

        return template
            .Replace("{{company}}", req.Company.Trim())
            .Replace("{{person_name}}", req.PersonName.Trim())
            .Replace("{{person_role}}", role)
            .Replace("{{job_title}}", job)
            .Replace("{{extra_context}}", extra)
            .Replace("{{my_bio}}", bio)
            .Replace("{{tone}}", tone)
            .Replace("{{char_limit}}", maxChars?.ToString() ?? "");
    }

    public static (string? Subject, string Body) ParseEmailParts(string rawOutput)
    {
        var lines = rawOutput.Replace("\r\n", "\n").Split('\n');
        if (lines.Length > 0 && lines[0].TrimStart().StartsWith("Subject:", StringComparison.OrdinalIgnoreCase))
        {
            var subject = lines[0].TrimStart()["Subject:".Length..].Trim();
            var body = string.Join('\n', lines.Skip(1)).Trim();
            return (subject, body);
        }
        return (null, rawOutput.Trim());
    }

    public static string CleanQuotes(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length >= 2 &&
            ((trimmed.StartsWith('"') && trimmed.EndsWith('"')) ||
             (trimmed.StartsWith('\'') && trimmed.EndsWith('\''))))
        {
            return trimmed[1..^1].Trim();
        }
        return trimmed;
    }

    public async Task<AiGenerateResponse> GenerateAsync(
        PromptTemplate template,
        AiGenerateRequest req,
        SettingsData settings,
        CancellationToken ct = default)
    {
        var userPrompt = RenderTemplate(template.UserPromptTemplate, req, settings.MyBio, template.MaxChars);
        var filledPrompt = $"{template.SystemPrompt}\n\n{userPrompt}".Trim();

        var isOllama = settings.Provider.Equals("ollama", StringComparison.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(settings.ApiKey) && !isOllama)
        {
            return new AiGenerateResponse(
                Output: "",
                Subject: null,
                Body: null,
                CharCount: 0,
                MaxChars: template.MaxChars,
                ProviderUsed: settings.Provider,
                FilledPrompt: filledPrompt,
                Warning: "No API key configured. Add an API key in Settings, or click 'Copy Prompt for ChatGPT Web' to paste it manually.");
        }

        var output = await CallModelAsync(settings, template.SystemPrompt, userPrompt, ct);
        output = CleanQuotes(output);

        string? warning = null;
        if (template.MaxChars is int max && output.Length > max)
        {
            var shortenPrompt =
                $"Shorten this LinkedIn message to STRICTLY {max} characters or fewer (including spaces). " +
                "Keep the referral ask and polite tone. Output only the shortened message:\n\n" + output;
            var shortened = CleanQuotes(await CallModelAsync(settings, template.SystemPrompt, shortenPrompt, ct));
            if (shortened.Length <= output.Length)
            {
                output = shortened;
            }
            if (output.Length > max)
            {
                warning = $"Output is {output.Length} characters (limit is {max}). Please trim slightly before sending.";
            }
        }

        string? subject = null;
        string? body = null;
        if (template.Key == "email_referral")
        {
            (subject, body) = ParseEmailParts(output);
        }

        return new AiGenerateResponse(
            Output: output,
            Subject: subject,
            Body: body,
            CharCount: output.Length,
            MaxChars: template.MaxChars,
            ProviderUsed: $"{settings.Provider} ({settings.Model})",
            FilledPrompt: filledPrompt,
            Warning: warning);
    }

    public async Task<(bool Ok, string Message)> TestConnectionAsync(SettingsData settings, CancellationToken ct = default)
    {
        try
        {
            var reply = await CallModelAsync(
                settings,
                "Reply with exactly: OK",
                "Ping",
                ct);
            return (true, $"Connected to {settings.Provider} ({settings.Model}). Reply: {reply.Trim()}");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private Task<string> CallModelAsync(
        SettingsData settings,
        string systemPrompt,
        string userPrompt,
        CancellationToken ct)
    {
        var isClaude = settings.Provider.Equals("claude", StringComparison.OrdinalIgnoreCase)
            || settings.ApiBaseUrl.Contains("anthropic.com", StringComparison.OrdinalIgnoreCase);

        return isClaude
            ? CallAnthropicMessagesAsync(settings, systemPrompt, userPrompt, ct)
            : CallChatCompletionsAsync(settings, systemPrompt, userPrompt, ct);
    }

    private async Task<string> CallAnthropicMessagesAsync(
        SettingsData settings,
        string systemPrompt,
        string userPrompt,
        CancellationToken ct)
    {
        var baseUrl = string.IsNullOrWhiteSpace(settings.ApiBaseUrl)
            ? "https://api.anthropic.com/v1"
            : settings.ApiBaseUrl.Trim().TrimEnd('/');
        var endpoint = $"{baseUrl}/messages";

        var payload = new
        {
            model = settings.Model,
            max_tokens = 1024,
            system = systemPrompt,
            messages = new[]
            {
                new { role = "user", content = userPrompt }
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };

        if (!string.IsNullOrWhiteSpace(settings.ApiKey))
        {
            request.Headers.Add("x-api-key", settings.ApiKey.Trim());
        }
        request.Headers.Add("anthropic-version", "2023-06-01");

        using var response = await _http.SendAsync(request, ct);
        var jsonText = await response.Content.ReadAsStringAsync(ct);

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Claude API returned {(int)response.StatusCode}: {ExtractErrorMessage(jsonText)}");
        }

        using var doc = JsonDocument.Parse(jsonText);
        if (doc.RootElement.TryGetProperty("content", out var blocks) && blocks.ValueKind == JsonValueKind.Array)
        {
            var sb = new StringBuilder();
            foreach (var block in blocks.EnumerateArray())
            {
                if (block.TryGetProperty("type", out var t) && t.GetString() == "text" &&
                    block.TryGetProperty("text", out var txt))
                {
                    sb.Append(txt.GetString());
                }
            }
            var result = sb.ToString().Trim();
            if (!string.IsNullOrWhiteSpace(result))
                return result;
        }

        throw new InvalidOperationException("Claude API returned an empty response.");
    }

    private async Task<string> CallChatCompletionsAsync(
        SettingsData settings,
        string systemPrompt,
        string userPrompt,
        CancellationToken ct)
    {
        var baseUrl = settings.ApiBaseUrl.Trim().TrimEnd('/');
        var endpoint = $"{baseUrl}/chat/completions";

        var payload = new
        {
            model = settings.Model,
            messages = new[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = userPrompt }
            },
            temperature = 0.7
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };

        if (!string.IsNullOrWhiteSpace(settings.ApiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey.Trim());
        }

        using var response = await _http.SendAsync(request, ct);
        var jsonText = await response.Content.ReadAsStringAsync(ct);

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"AI API returned {(int)response.StatusCode}: {ExtractErrorMessage(jsonText)}");
        }

        using var doc = JsonDocument.Parse(jsonText);
        if (doc.RootElement.TryGetProperty("choices", out var choices) &&
            choices.GetArrayLength() > 0)
        {
            var content = choices[0].GetProperty("message").GetProperty("content").GetString();
            if (!string.IsNullOrWhiteSpace(content))
                return content.Trim();
        }

        throw new InvalidOperationException("AI API returned an empty response.");
    }

    private static string ExtractErrorMessage(string rawJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            if (doc.RootElement.TryGetProperty("error", out var err) &&
                err.TryGetProperty("message", out var msg))
            {
                return msg.GetString() ?? rawJson;
            }
        }
        catch
        {
            // Fallback to raw snippet
        }
        return rawJson.Length > 250 ? rawJson[..250] + "..." : rawJson;
    }
}
