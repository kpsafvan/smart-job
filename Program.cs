using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using SmartRecrutee;

internal static class Program
{
    private const int PreferredPort = 18420;

    [STAThread]
    private static void Main(string[] args)
    {
        var headless = args.Contains("--headless", StringComparer.OrdinalIgnoreCase);

        using var singleInstanceMutex = new Mutex(true, @"Local\SmartRecrutee_SingleInstance", out bool isFirstInstance);
        var appDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SmartRecrutee");
        Directory.CreateDirectory(appDataDir);
        var urlFilePath = Path.Combine(appDataDir, "server.url");

        if (!isFirstInstance && !headless)
        {
            var existingUrl = File.Exists(urlFilePath)
                ? File.ReadAllText(urlFilePath).Trim()
                : $"http://127.0.0.1:{PreferredPort}";
            OpenBrowser(existingUrl);
            return;
        }

        var port = FindAvailablePort(PreferredPort);
        var baseUrl = $"http://127.0.0.1:{port}";
        File.WriteAllText(urlFilePath, baseUrl);

        var db = new Database();
        var ai = new AiService();

        var builder = WebApplication.CreateBuilder(args);
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls(baseUrl);

        var app = builder.Build();

        Action<List<ReminderNotification>>? onNotify = null;
        MapRoutes(app, db, ai, () => onNotify);

        app.Start();

        if (headless)
        {
            Console.WriteLine($"SmartRecrutee running at {baseUrl}");
            app.WaitForShutdown();
            return;
        }

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        using var trayIcon = CreateTrayIcon(baseUrl, db, app);
        onNotify = notifications => ShowReminderBalloon(trayIcon, notifications);

        // Check reminders shortly after startup, then every 60 seconds
        var startupTimer = new System.Windows.Forms.Timer { Interval = 1500 };
        startupTimer.Tick += (_, _) =>
        {
            startupTimer.Stop();
            startupTimer.Dispose();
            var due = db.ProcessDueReminders();
            if (due.Count > 0)
            {
                ShowReminderBalloon(trayIcon, due);
            }
        };
        startupTimer.Start();

        var pollTimer = new System.Windows.Forms.Timer { Interval = 60_000 };
        pollTimer.Tick += (_, _) =>
        {
            var due = db.ProcessDueReminders();
            if (due.Count > 0)
            {
                ShowReminderBalloon(trayIcon, due);
            }
        };
        pollTimer.Start();

        OpenBrowser(baseUrl);
        Application.Run();

        pollTimer.Stop();
        app.StopAsync().GetAwaiter().GetResult();
    }

    private static void MapRoutes(
        WebApplication app,
        Database db,
        AiService ai,
        Func<Action<List<ReminderNotification>>?> getNotifyCallback)
    {
        // Embedded static UI files
        app.MapGet("/", () => ServeEmbeddedResource("index.html", "text/html; charset=utf-8"));
        app.MapGet("/styles.css", () => ServeEmbeddedResource("styles.css", "text/css; charset=utf-8"));
        app.MapGet("/app.js", () => ServeEmbeddedResource("app.js", "application/javascript; charset=utf-8"));

        // Health
        app.MapGet("/api/health", () => Results.Ok(new { ok = true, dbPath = db.DbPath }));

        // Todos
        app.MapGet("/api/todos", (string? category, string? search) =>
        {
            var due = db.ProcessDueReminders();
            if (due.Count > 0)
            {
                getNotifyCallback()?.Invoke(due);
            }
            return Results.Ok(db.GetTodos(category, search));
        });

        app.MapPost("/api/todos", (TodoCreateRequest req) =>
        {
            if (string.IsNullOrWhiteSpace(req.Title))
                return Results.BadRequest(new { error = "Title is required." });
            return Results.Ok(db.CreateManualTodo(req));
        });

        app.MapPost("/api/todos/{id:long}/complete", (long id, TodoCompleteRequest? req) =>
        {
            var item = db.CompleteTodo(id, req);
            return item is null ? Results.NotFound() : Results.Ok(item);
        });

        app.MapPost("/api/todos/{id:long}/reopen", (long id) =>
        {
            var item = db.ReopenTodo(id);
            return item is null ? Results.NotFound() : Results.Ok(item);
        });

        app.MapPost("/api/todos/{id:long}/snooze", (long id, SnoozeRequest req) =>
            db.SnoozeTodo(id, req.Days) ? Results.Ok(new { ok = true }) : Results.NotFound());

        app.MapDelete("/api/todos/{id:long}", (long id) =>
            db.DeleteTodo(id) ? Results.Ok(new { ok = true }) : Results.NotFound());

        // Outreach (LinkedIn & Email)
        app.MapGet("/api/outreach", (string? channel, string? search) =>
            Results.Ok(db.GetOutreach(channel, search)));

        app.MapPost("/api/outreach", (OutreachRequest req) =>
        {
            if (string.IsNullOrWhiteSpace(req.Company) || string.IsNullOrWhiteSpace(req.PersonName))
                return Results.BadRequest(new { error = "Company and Person Name are required." });

            var created = db.CreateOutreach(req);
            var due = db.ProcessDueReminders();
            if (due.Count > 0)
            {
                getNotifyCallback()?.Invoke(due);
            }
            return Results.Ok(created);
        });

        app.MapPut("/api/outreach/{id:long}", (long id, OutreachRequest req) =>
        {
            if (string.IsNullOrWhiteSpace(req.Company) || string.IsNullOrWhiteSpace(req.PersonName))
                return Results.BadRequest(new { error = "Company and Person Name are required." });

            var updated = db.UpdateOutreach(id, req);
            return updated is null ? Results.NotFound() : Results.Ok(updated);
        });

        app.MapPatch("/api/outreach/{id:long}/status", (long id, OutreachStatusRequest req) =>
        {
            var updated = db.UpdateOutreachStatus(id, req.Status, req.ReminderDays);
            return updated is null ? Results.NotFound() : Results.Ok(updated);
        });

        app.MapDelete("/api/outreach/{id:long}", (long id) =>
            db.DeleteOutreach(id) ? Results.Ok(new { ok = true }) : Results.NotFound());

        // Prompts
        app.MapGet("/api/prompts", () => Results.Ok(db.GetPrompts()));

        app.MapPut("/api/prompts/{key}", (string key, PromptUpdateRequest req) =>
        {
            var updated = db.UpdatePrompt(key, req);
            return updated is null ? Results.NotFound() : Results.Ok(updated);
        });

        app.MapPost("/api/prompts/{key}/reset", (string key) =>
        {
            var reset = db.ResetPrompt(key);
            return reset is null ? Results.NotFound() : Results.Ok(reset);
        });

        // AI Generation
        app.MapPost("/api/ai/generate", async (AiGenerateRequest req, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(req.Company) || string.IsNullOrWhiteSpace(req.PersonName))
                return Results.BadRequest(new { error = "Company and Person Name are required." });

            var template = db.GetPromptByKey(req.Mode);
            if (template is null)
                return Results.NotFound(new { error = "Unknown prompt mode." });

            var settings = db.GetSettings();
            try
            {
                var result = await ai.GenerateAsync(template, req, settings, ct);
                return Results.Ok(result);
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        });

        app.MapPost("/api/ai/test", async (SettingsData settings, CancellationToken ct) =>
        {
            var (ok, message) = await ai.TestConnectionAsync(settings, ct);
            return ok ? Results.Ok(new { ok, message }) : Results.BadRequest(new { ok, message });
        });

        // Settings
        app.MapGet("/api/settings", () => Results.Ok(db.GetSettings()));
        app.MapPut("/api/settings", (SettingsData req) => Results.Ok(db.SaveSettings(req)));

        // Reminders
        app.MapPost("/api/reminders/check", () =>
        {
            var due = db.ProcessDueReminders();
            if (due.Count > 0)
            {
                getNotifyCallback()?.Invoke(due);
            }
            return Results.Ok(new { count = due.Count, items = due });
        });

        // CSV Export
        app.MapGet("/api/export/csv", () =>
        {
            var rows = db.GetOutreach();
            var sb = new StringBuilder();
            sb.AppendLine("Id,Channel,Company,PersonName,PersonRole,ContactInfo,JobTitle,Subject,MessageBody,Status,SentAt,ReminderDays,ReminderAt");
            foreach (var r in rows)
            {
                sb.AppendLine(string.Join(",",
                    Csv(r.Id.ToString()),
                    Csv(r.Channel),
                    Csv(r.Company),
                    Csv(r.PersonName),
                    Csv(r.PersonRole),
                    Csv(r.ContactInfo),
                    Csv(r.JobTitle),
                    Csv(r.Subject),
                    Csv(r.MessageBody),
                    Csv(r.Status),
                    Csv(r.SentAt),
                    Csv(r.ReminderDays.ToString()),
                    Csv(r.ReminderAt)));
            }
            return Results.File(Encoding.UTF8.GetBytes(sb.ToString()), "text/csv; charset=utf-8", "smartrecrutee-outreach-export.csv");
        });
    }

    private static string Csv(string? value)
    {
        var v = (value ?? "").Replace("\"", "\"\"");
        return $"\"{v}\"";
    }

    private static IResult ServeEmbeddedResource(string fileName, string contentType)
    {
        var asm = Assembly.GetExecutingAssembly();
        var resName = asm.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith($".wwwroot.{fileName}", StringComparison.OrdinalIgnoreCase));

        if (resName is null)
            return Results.NotFound($"Missing embedded resource: {fileName}");

        using var stream = asm.GetManifestResourceStream(resName)!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return Results.Content(reader.ReadToEnd(), contentType);
    }

    private static NotifyIcon CreateTrayIcon(string baseUrl, Database db, WebApplication app)
    {
        var tray = new NotifyIcon
        {
            Icon = CreateBadgeIcon(),
            Text = "Smart Recrutee — Job Outreach Tracker",
            Visible = true
        };

        var menu = new ContextMenuStrip();
        menu.Items.Add("Open Smart Recrutee", null, (_, _) => OpenBrowser(baseUrl));
        menu.Items.Add("Check Reminders Now", null, (_, _) =>
        {
            var due = db.ProcessDueReminders();
            if (due.Count > 0)
                ShowReminderBalloon(tray, due);
            else
                tray.ShowBalloonTip(4000, "Smart Recrutee", "No new follow-up reminders are due right now.", ToolTipIcon.Info);
        });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) =>
        {
            tray.Visible = false;
            Application.ExitThread();
        });

        tray.ContextMenuStrip = menu;
        tray.DoubleClick += (_, _) => OpenBrowser(baseUrl);
        tray.BalloonTipClicked += (_, _) => OpenBrowser($"{baseUrl}/#todos");
        return tray;
    }

    private static void ShowReminderBalloon(NotifyIcon tray, List<ReminderNotification> due)
    {
        if (due.Count == 0) return;

        var title = due.Count == 1
            ? "Follow-Up Reminder (3 Days)"
            : $"{due.Count} Follow-Up Reminders Due";

        var body = due.Count == 1
            ? $"Time to follow up with {due[0].PersonName} at {due[0].Company} ({(due[0].Channel == "linkedin" ? "LinkedIn" : "Email")}). Click to open To-Do list."
            : $"{due.Count} outreach follow-ups are ready on your To-Do checklist. Click to view.";

        tray.ShowBalloonTip(10_000, title, body, ToolTipIcon.Info);
    }

    private static System.Drawing.Icon CreateBadgeIcon()
    {
        using var bmp = new System.Drawing.Bitmap(32, 32);
        using (var g = System.Drawing.Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(System.Drawing.Color.Transparent);
            using var bgBrush = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(37, 99, 235));
            g.FillEllipse(bgBrush, 1, 1, 30, 30);
            using var font = new System.Drawing.Font("Segoe UI", 16, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Pixel);
            using var textBrush = new System.Drawing.SolidBrush(System.Drawing.Color.White);
            var sf = new System.Drawing.StringFormat
            {
                Alignment = System.Drawing.StringAlignment.Center,
                LineAlignment = System.Drawing.StringAlignment.Center
            };
            g.DrawString("S", font, textBrush, new System.Drawing.RectangleF(0, 1, 32, 31), sf);
        }
        return System.Drawing.Icon.FromHandle(bmp.GetHicon());
    }

    private static void OpenBrowser(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            // Ignore if browser launch fails
        }
    }

    private static int FindAvailablePort(int preferred)
    {
        try
        {
            using var probe = new TcpListener(IPAddress.Loopback, preferred);
            probe.Start();
            probe.Stop();
            return preferred;
        }
        catch
        {
            using var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }
    }
}
