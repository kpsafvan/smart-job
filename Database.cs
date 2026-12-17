using Microsoft.Data.Sqlite;

namespace SmartRecrutee;

public sealed class Database
{
    public string DbPath { get; }
    private readonly string _connectionString;

    public static readonly string[] TerminalStatuses = ["replied", "referred", "interview", "closed"];
    public static readonly string[] ActiveReminderStatuses = ["sent", "follow_up_needed", "followed_up"];

    public Database(string? dbPath = null)
    {
        var envPath = Environment.GetEnvironmentVariable("SMARTRECRUTEE_DB_PATH");
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var defaultPath = Path.Combine(localAppData, "SmartRecrutee", "smartrecrutee.db");
        DbPath = dbPath
            ?? (!string.IsNullOrWhiteSpace(envPath) ? envPath : null)
            ?? defaultPath;

        var dir = Path.GetDirectoryName(DbPath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        if (dbPath is null && string.IsNullOrWhiteSpace(envPath) && !File.Exists(DbPath))
        {
            var legacyDb = Path.Combine(localAppData, "JobTrackAI", "jobtrack.db");
            if (File.Exists(legacyDb))
            {
                File.Copy(legacyDb, DbPath);
            }
        }

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = DbPath,
            Mode = SqliteOpenMode.ReadWriteCreate
        }.ToString();

        Initialize();
    }

    private SqliteConnection OpenConnection()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using var pragma = conn.CreateCommand();
        pragma.CommandText = "PRAGMA foreign_keys = ON;";
        pragma.ExecuteNonQuery();
        return conn;
    }

    private void Initialize()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS outreach_entries (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                channel TEXT NOT NULL,
                company TEXT NOT NULL,
                person_name TEXT NOT NULL,
                person_role TEXT NOT NULL DEFAULT '',
                contact_info TEXT NOT NULL DEFAULT '',
                job_title TEXT NOT NULL DEFAULT '',
                subject TEXT NOT NULL DEFAULT '',
                message_body TEXT NOT NULL DEFAULT '',
                status TEXT NOT NULL DEFAULT 'sent',
                sent_at TEXT NOT NULL,
                reminder_days INTEGER NOT NULL DEFAULT 3,
                reminder_at TEXT NOT NULL,
                notified_at TEXT,
                created_at TEXT NOT NULL,
                updated_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS todos (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                outreach_id INTEGER,
                title TEXT NOT NULL,
                notes TEXT NOT NULL DEFAULT '',
                category TEXT NOT NULL DEFAULT 'manual',
                due_at TEXT NOT NULL,
                is_completed INTEGER NOT NULL DEFAULT 0,
                completed_at TEXT,
                created_at TEXT NOT NULL,
                FOREIGN KEY (outreach_id) REFERENCES outreach_entries(id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS prompt_templates (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                key TEXT NOT NULL UNIQUE,
                label TEXT NOT NULL,
                system_prompt TEXT NOT NULL,
                user_prompt_template TEXT NOT NULL,
                default_system_prompt TEXT NOT NULL,
                default_user_prompt_template TEXT NOT NULL,
                max_chars INTEGER,
                updated_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS settings (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );
            """;
        cmd.ExecuteNonQuery();

        SeedDefaults(conn);
    }

    private static void SeedDefaults(SqliteConnection conn)
    {
        var now = UtcNowIso();

        SeedPrompt(
            conn,
            key: "linkedin_referral",
            label: "LinkedIn Referral Request (<= 200 chars)",
            systemPrompt: "You write ultra-concise, polite, human-sounding LinkedIn referral request messages. You MUST keep the entire response strictly 200 characters or fewer, including spaces and punctuation. Output only the message text with no quotes, labels, or explanations.",
            userPrompt: "Write a LinkedIn message to {{person_name}} ({{person_role}}) at {{company}} asking for a referral for the {{job_title}} role. Extra context: {{extra_context}}. About me: {{my_bio}}. Tone: {{tone}}. Strict maximum length: 200 characters.",
            maxChars: 200,
            now: now);

        SeedPrompt(
            conn,
            key: "email_referral",
            label: "Email Outreach / Referral Generator",
            systemPrompt: "You write clear, respectful, high-response job referral and cold outreach emails. Keep the body concise (100-150 words). Format your response strictly with 'Subject: <subject line>' on the first line, followed by a blank line and the email body.",
            userPrompt: "Write an email to {{person_name}} ({{person_role}}) at {{company}} asking for a referral or brief chat regarding the {{job_title}} position. Extra context: {{extra_context}}. My background: {{my_bio}}. Tone: {{tone}}.",
            maxChars: null,
            now: now);

        var defaultSettings = new Dictionary<string, string>
        {
            ["my_bio"] = "",
            ["provider"] = "openai",
            ["api_base_url"] = "https://api.openai.com/v1",
            ["model"] = "gpt-4o-mini",
            ["api_key"] = "",
            ["default_reminder_days"] = "3"
        };

        foreach (var kv in defaultSettings)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT OR IGNORE INTO settings (key, value) VALUES ($k, $v);";
            cmd.Parameters.AddWithValue("$k", kv.Key);
            cmd.Parameters.AddWithValue("$v", kv.Value);
            cmd.ExecuteNonQuery();
        }
    }

    private static void SeedPrompt(
        SqliteConnection conn,
        string key,
        string label,
        string systemPrompt,
        string userPrompt,
        int? maxChars,
        string now)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT OR IGNORE INTO prompt_templates
                (key, label, system_prompt, user_prompt_template, default_system_prompt, default_user_prompt_template, max_chars, updated_at)
            VALUES
                ($key, $label, $sys, $usr, $sys, $usr, $max, $now);
            """;
        cmd.Parameters.AddWithValue("$key", key);
        cmd.Parameters.AddWithValue("$label", label);
        cmd.Parameters.AddWithValue("$sys", systemPrompt);
        cmd.Parameters.AddWithValue("$usr", userPrompt);
        cmd.Parameters.AddWithValue("$max", maxChars.HasValue ? maxChars.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("$now", now);
        cmd.ExecuteNonQuery();
    }

    public static string UtcNowIso(DateTime? dt = null) =>
        (dt ?? DateTime.UtcNow).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ");

    public static string ParseToUtcIso(string? input, DateTime fallbackUtc)
    {
        if (string.IsNullOrWhiteSpace(input))
            return UtcNowIso(fallbackUtc);

        if (DateTime.TryParse(input, null, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out var parsed))
            return UtcNowIso(parsed);

        return UtcNowIso(fallbackUtc);
    }

    // --- Outreach ---

    public List<OutreachEntry> GetOutreach(string? channel = null, string? search = null)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();

        var clauses = new List<string>();
        if (!string.IsNullOrWhiteSpace(channel))
        {
            clauses.Add("LOWER(channel) = LOWER($channel)");
            cmd.Parameters.AddWithValue("$channel", channel.Trim());
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            clauses.Add("(LOWER(company) LIKE $q OR LOWER(person_name) LIKE $q OR LOWER(job_title) LIKE $q OR LOWER(contact_info) LIKE $q)");
            cmd.Parameters.AddWithValue("$q", $"%{search.Trim().ToLowerInvariant()}%");
        }

        var where = clauses.Count > 0 ? "WHERE " + string.Join(" AND ", clauses) : "";
        cmd.CommandText = $"""
            SELECT id, channel, company, person_name, person_role, contact_info, job_title,
                   subject, message_body, status, sent_at, reminder_days, reminder_at,
                   notified_at, created_at, updated_at
            FROM outreach_entries
            {where}
            ORDER BY LOWER(company) ASC, LOWER(person_name) ASC, sent_at DESC;
            """;

        var list = new List<OutreachEntry>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(ReadOutreach(reader));
        }
        return list;
    }

    public OutreachEntry? GetOutreachById(long id)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, channel, company, person_name, person_role, contact_info, job_title,
                   subject, message_body, status, sent_at, reminder_days, reminder_at,
                   notified_at, created_at, updated_at
            FROM outreach_entries WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", id);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadOutreach(reader) : null;
    }

    public OutreachEntry CreateOutreach(OutreachRequest req)
    {
        var nowUtc = DateTime.UtcNow;
        var nowIso = UtcNowIso(nowUtc);
        var sentAtIso = ParseToUtcIso(req.SentAt, nowUtc);
        var sentUtc = DateTime.Parse(sentAtIso, null, System.Globalization.DateTimeStyles.RoundtripKind);
        var defaultDays = GetSettings().DefaultReminderDays;
        var reminderDays = req.ReminderDays is > 0 ? req.ReminderDays.Value : defaultDays;
        var reminderAtIso = UtcNowIso(sentUtc.AddDays(reminderDays));
        var status = string.IsNullOrWhiteSpace(req.Status) ? "sent" : req.Status.Trim().ToLowerInvariant();
        var channel = req.Channel.Trim().ToLowerInvariant();

        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO outreach_entries
                (channel, company, person_name, person_role, contact_info, job_title,
                 subject, message_body, status, sent_at, reminder_days, reminder_at,
                 notified_at, created_at, updated_at)
            VALUES
                ($channel, $company, $person, $role, $contact, $job,
                 $subject, $body, $status, $sent, $days, $rem,
                 NULL, $now, $now);
            SELECT last_insert_rowid();
            """;
        cmd.Parameters.AddWithValue("$channel", channel);
        cmd.Parameters.AddWithValue("$company", req.Company.Trim());
        cmd.Parameters.AddWithValue("$person", req.PersonName.Trim());
        cmd.Parameters.AddWithValue("$role", (req.PersonRole ?? "").Trim());
        cmd.Parameters.AddWithValue("$contact", (req.ContactInfo ?? "").Trim());
        cmd.Parameters.AddWithValue("$job", (req.JobTitle ?? "").Trim());
        cmd.Parameters.AddWithValue("$subject", (req.Subject ?? "").Trim());
        cmd.Parameters.AddWithValue("$body", (req.MessageBody ?? "").Trim());
        cmd.Parameters.AddWithValue("$status", status);
        cmd.Parameters.AddWithValue("$sent", sentAtIso);
        cmd.Parameters.AddWithValue("$days", reminderDays);
        cmd.Parameters.AddWithValue("$rem", reminderAtIso);
        cmd.Parameters.AddWithValue("$now", nowIso);

        var id = Convert.ToInt64(cmd.ExecuteScalar());
        return GetOutreachById(id)!;
    }

    public OutreachEntry? UpdateOutreach(long id, OutreachRequest req)
    {
        var existing = GetOutreachById(id);
        if (existing is null) return null;

        var nowIso = UtcNowIso();
        var sentAtIso = string.IsNullOrWhiteSpace(req.SentAt)
            ? existing.SentAt
            : ParseToUtcIso(req.SentAt, DateTime.UtcNow);
        var sentUtc = DateTime.Parse(sentAtIso, null, System.Globalization.DateTimeStyles.RoundtripKind);
        var reminderDays = req.ReminderDays is > 0 ? req.ReminderDays.Value : existing.ReminderDays;
        var reminderAtIso = UtcNowIso(sentUtc.AddDays(reminderDays));
        var status = string.IsNullOrWhiteSpace(req.Status) ? existing.Status : req.Status.Trim().ToLowerInvariant();

        var timingChanged = sentAtIso != existing.SentAt || reminderDays != existing.ReminderDays;

        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE outreach_entries
            SET channel = $channel,
                company = $company,
                person_name = $person,
                person_role = $role,
                contact_info = $contact,
                job_title = $job,
                subject = $subject,
                message_body = $body,
                status = $status,
                sent_at = $sent,
                reminder_days = $days,
                reminder_at = $rem,
                notified_at = CASE WHEN $resetNotified = 1 THEN NULL ELSE notified_at END,
                updated_at = $now
            WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$channel", string.IsNullOrWhiteSpace(req.Channel) ? existing.Channel : req.Channel.Trim().ToLowerInvariant());
        cmd.Parameters.AddWithValue("$company", req.Company.Trim());
        cmd.Parameters.AddWithValue("$person", req.PersonName.Trim());
        cmd.Parameters.AddWithValue("$role", (req.PersonRole ?? "").Trim());
        cmd.Parameters.AddWithValue("$contact", (req.ContactInfo ?? "").Trim());
        cmd.Parameters.AddWithValue("$job", (req.JobTitle ?? "").Trim());
        cmd.Parameters.AddWithValue("$subject", (req.Subject ?? "").Trim());
        cmd.Parameters.AddWithValue("$body", (req.MessageBody ?? "").Trim());
        cmd.Parameters.AddWithValue("$status", status);
        cmd.Parameters.AddWithValue("$sent", sentAtIso);
        cmd.Parameters.AddWithValue("$days", reminderDays);
        cmd.Parameters.AddWithValue("$rem", reminderAtIso);
        cmd.Parameters.AddWithValue("$resetNotified", timingChanged ? 1 : 0);
        cmd.Parameters.AddWithValue("$now", nowIso);
        cmd.ExecuteNonQuery();

        if (TerminalStatuses.Contains(status))
        {
            CompleteOpenTodosForOutreach(conn, id, nowIso);
        }

        return GetOutreachById(id);
    }

    public OutreachEntry? UpdateOutreachStatus(long id, string status, int? followUpDays = null)
    {
        var existing = GetOutreachById(id);
        if (existing is null) return null;

        var normalized = status.Trim().ToLowerInvariant();
        var nowUtc = DateTime.UtcNow;
        var nowIso = UtcNowIso(nowUtc);

        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();

        if (normalized == "followed_up")
        {
            var days = followUpDays is > 0 ? followUpDays.Value : existing.ReminderDays;
            var nextReminder = UtcNowIso(nowUtc.AddDays(days));
            cmd.CommandText = """
                UPDATE outreach_entries
                SET status = $status,
                    reminder_days = $days,
                    reminder_at = $rem,
                    notified_at = NULL,
                    updated_at = $now
                WHERE id = $id;
                """;
            cmd.Parameters.AddWithValue("$days", days);
            cmd.Parameters.AddWithValue("$rem", nextReminder);
        }
        else
        {
            cmd.CommandText = """
                UPDATE outreach_entries
                SET status = $status,
                    updated_at = $now
                WHERE id = $id;
                """;
        }

        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$status", normalized);
        cmd.Parameters.AddWithValue("$now", nowIso);
        cmd.ExecuteNonQuery();

        if (normalized == "followed_up" || TerminalStatuses.Contains(normalized))
        {
            CompleteOpenTodosForOutreach(conn, id, nowIso);
        }

        return GetOutreachById(id);
    }

    public bool DeleteOutreach(long id)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM outreach_entries WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        return cmd.ExecuteNonQuery() > 0;
    }

    private static void CompleteOpenTodosForOutreach(SqliteConnection conn, long outreachId, string nowIso)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE todos
            SET is_completed = 1, completed_at = $now
            WHERE outreach_id = $oid AND is_completed = 0;
            """;
        cmd.Parameters.AddWithValue("$oid", outreachId);
        cmd.Parameters.AddWithValue("$now", nowIso);
        cmd.ExecuteNonQuery();
    }

    private static OutreachEntry ReadOutreach(SqliteDataReader r) => new(
        Id: r.GetInt64(0),
        Channel: r.GetString(1),
        Company: r.GetString(2),
        PersonName: r.GetString(3),
        PersonRole: r.GetString(4),
        ContactInfo: r.GetString(5),
        JobTitle: r.GetString(6),
        Subject: r.GetString(7),
        MessageBody: r.GetString(8),
        Status: r.GetString(9),
        SentAt: r.GetString(10),
        ReminderDays: r.GetInt32(11),
        ReminderAt: r.GetString(12),
        NotifiedAt: r.IsDBNull(13) ? null : r.GetString(13),
        CreatedAt: r.GetString(14),
        UpdatedAt: r.GetString(15));

    // --- Todos ---

    public List<TodoItem> GetTodos(string? category = null, string? search = null)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();

        var clauses = new List<string>();
        if (!string.IsNullOrWhiteSpace(category) && category != "all")
        {
            clauses.Add("LOWER(t.category) = LOWER($cat)");
            cmd.Parameters.AddWithValue("$cat", category.Trim());
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            clauses.Add("(LOWER(t.title) LIKE $q OR LOWER(t.notes) LIKE $q OR LOWER(COALESCE(o.company, '')) LIKE $q OR LOWER(COALESCE(o.person_name, '')) LIKE $q)");
            cmd.Parameters.AddWithValue("$q", $"%{search.Trim().ToLowerInvariant()}%");
        }

        var where = clauses.Count > 0 ? "WHERE " + string.Join(" AND ", clauses) : "";
        cmd.CommandText = $"""
            SELECT t.id, t.outreach_id, t.title, t.notes, t.category,
                   o.company, o.person_name, o.contact_info, o.subject, o.message_body,
                   t.due_at, t.is_completed, t.completed_at, t.created_at
            FROM todos t
            LEFT JOIN outreach_entries o ON o.id = t.outreach_id
            {where}
            ORDER BY t.is_completed ASC, t.due_at ASC, t.id DESC;
            """;

        var list = new List<TodoItem>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(ReadTodo(reader));
        }
        return list;
    }

    public TodoItem? GetTodoById(long id)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT t.id, t.outreach_id, t.title, t.notes, t.category,
                   o.company, o.person_name, o.contact_info, o.subject, o.message_body,
                   t.due_at, t.is_completed, t.completed_at, t.created_at
            FROM todos t
            LEFT JOIN outreach_entries o ON o.id = t.outreach_id
            WHERE t.id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", id);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadTodo(reader) : null;
    }

    public TodoItem CreateManualTodo(TodoCreateRequest req)
    {
        var nowUtc = DateTime.UtcNow;
        var nowIso = UtcNowIso(nowUtc);
        var dueIso = ParseToUtcIso(req.DueAt, nowUtc);

        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO todos (outreach_id, title, notes, category, due_at, is_completed, completed_at, created_at)
            VALUES (NULL, $title, $notes, 'manual', $due, 0, NULL, $now);
            SELECT last_insert_rowid();
            """;
        cmd.Parameters.AddWithValue("$title", req.Title.Trim());
        cmd.Parameters.AddWithValue("$notes", (req.Notes ?? "").Trim());
        cmd.Parameters.AddWithValue("$due", dueIso);
        cmd.Parameters.AddWithValue("$now", nowIso);

        var id = Convert.ToInt64(cmd.ExecuteScalar());
        return GetTodoById(id)!;
    }

    public TodoItem? CompleteTodo(long id, TodoCompleteRequest? req = null)
    {
        var existing = GetTodoById(id);
        if (existing is null) return null;

        var nowIso = UtcNowIso();
        using (var conn = OpenConnection())
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                UPDATE todos
                SET is_completed = 1, completed_at = $now
                WHERE id = $id;
                """;
            cmd.Parameters.AddWithValue("$id", id);
            cmd.Parameters.AddWithValue("$now", nowIso);
            cmd.ExecuteNonQuery();
        }

        if (existing.OutreachId.HasValue && !string.IsNullOrWhiteSpace(req?.OutreachStatus))
        {
            UpdateOutreachStatus(existing.OutreachId.Value, req.OutreachStatus, req.FollowUpDays);
        }

        return GetTodoById(id);
    }

    public TodoItem? ReopenTodo(long id)
    {
        var existing = GetTodoById(id);
        if (existing is null) return null;

        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE todos SET is_completed = 0, completed_at = NULL WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
        return GetTodoById(id);
    }

    public bool SnoozeTodo(long id, int days)
    {
        if (days <= 0) days = 1;
        var existing = GetTodoById(id);
        if (existing is null) return false;

        var nowUtc = DateTime.UtcNow;
        var newDueUtc = nowUtc.AddDays(days);
        var newDueIso = UtcNowIso(newDueUtc);

        using var conn = OpenConnection();

        if (existing.OutreachId.HasValue)
        {
            // Remove the due checklist row and push reminder_at forward so it re-appears only when due again
            using var del = conn.CreateCommand();
            del.CommandText = "DELETE FROM todos WHERE id = $id;";
            del.Parameters.AddWithValue("$id", id);
            del.ExecuteNonQuery();

            using var upd = conn.CreateCommand();
            upd.CommandText = """
                UPDATE outreach_entries
                SET reminder_at = $rem,
                    notified_at = NULL,
                    status = CASE WHEN status = 'follow_up_needed' THEN 'sent' ELSE status END,
                    updated_at = $now
                WHERE id = $oid;
                """;
            upd.Parameters.AddWithValue("$rem", newDueIso);
            upd.Parameters.AddWithValue("$now", UtcNowIso(nowUtc));
            upd.Parameters.AddWithValue("$oid", existing.OutreachId.Value);
            upd.ExecuteNonQuery();
        }
        else
        {
            using var upd = conn.CreateCommand();
            upd.CommandText = "UPDATE todos SET due_at = $due WHERE id = $id;";
            upd.Parameters.AddWithValue("$due", newDueIso);
            upd.Parameters.AddWithValue("$id", id);
            upd.ExecuteNonQuery();
        }

        return true;
    }

    public bool DeleteTodo(long id)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM todos WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        return cmd.ExecuteNonQuery() > 0;
    }

    private static TodoItem ReadTodo(SqliteDataReader r) => new(
        Id: r.GetInt64(0),
        OutreachId: r.IsDBNull(1) ? null : r.GetInt64(1),
        Title: r.GetString(2),
        Notes: r.GetString(3),
        Category: r.GetString(4),
        Company: r.IsDBNull(5) ? null : r.GetString(5),
        PersonName: r.IsDBNull(6) ? null : r.GetString(6),
        ContactInfo: r.IsDBNull(7) ? null : r.GetString(7),
        OriginalSubject: r.IsDBNull(8) ? null : r.GetString(8),
        OriginalMessage: r.IsDBNull(9) ? null : r.GetString(9),
        DueAt: r.GetString(10),
        IsCompleted: r.GetInt32(11) == 1,
        CompletedAt: r.IsDBNull(12) ? null : r.GetString(12),
        CreatedAt: r.GetString(13));

    // --- Reminder Sync ---

    public List<ReminderNotification> ProcessDueReminders(DateTime? utcNowOverride = null)
    {
        var nowUtc = utcNowOverride ?? DateTime.UtcNow;
        var nowIso = UtcNowIso(nowUtc);
        var notifications = new List<ReminderNotification>();

        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();

        var dueEntries = new List<(long Id, string Channel, string Company, string Person, string Role, string ReminderAt, string? NotifiedAt)>();
        using (var select = conn.CreateCommand())
        {
            select.Transaction = tx;
            select.CommandText = """
                SELECT id, channel, company, person_name, job_title, reminder_at, notified_at
                FROM outreach_entries
                WHERE status IN ('sent', 'follow_up_needed', 'followed_up')
                  AND reminder_at <= $now;
                """;
            select.Parameters.AddWithValue("$now", nowIso);
            using var reader = select.ExecuteReader();
            while (reader.Read())
            {
                dueEntries.Add((
                    reader.GetInt64(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.GetString(5),
                    reader.IsDBNull(6) ? null : reader.GetString(6)));
            }
        }

        foreach (var entry in dueEntries)
        {
            // Ensure an open follow-up To-Do exists once due
            using (var checkTodo = conn.CreateCommand())
            {
                checkTodo.Transaction = tx;
                checkTodo.CommandText = "SELECT COUNT(1) FROM todos WHERE outreach_id = $oid AND is_completed = 0;";
                checkTodo.Parameters.AddWithValue("$oid", entry.Id);
                var exists = Convert.ToInt64(checkTodo.ExecuteScalar()) > 0;

                if (!exists)
                {
                    var channelLabel = entry.Channel == "linkedin" ? "LinkedIn" : "Email";
                    var title = $"Follow up with {entry.Person} at {entry.Company} ({channelLabel})";
                    var notes = string.IsNullOrWhiteSpace(entry.Role) ? "" : $"Role: {entry.Role}";

                    using var insertTodo = conn.CreateCommand();
                    insertTodo.Transaction = tx;
                    insertTodo.CommandText = """
                        INSERT INTO todos (outreach_id, title, notes, category, due_at, is_completed, completed_at, created_at)
                        VALUES ($oid, $title, $notes, $cat, $due, 0, NULL, $now);
                        """;
                    insertTodo.Parameters.AddWithValue("$oid", entry.Id);
                    insertTodo.Parameters.AddWithValue("$title", title);
                    insertTodo.Parameters.AddWithValue("$notes", notes);
                    insertTodo.Parameters.AddWithValue("$cat", entry.Channel);
                    insertTodo.Parameters.AddWithValue("$due", entry.ReminderAt);
                    insertTodo.Parameters.AddWithValue("$now", nowIso);
                    insertTodo.ExecuteNonQuery();
                }
            }

            if (entry.NotifiedAt is null)
            {
                using var markNotified = conn.CreateCommand();
                markNotified.Transaction = tx;
                markNotified.CommandText = """
                    UPDATE outreach_entries
                    SET notified_at = $now,
                        status = CASE WHEN status = 'sent' THEN 'follow_up_needed' ELSE status END,
                        updated_at = $now
                    WHERE id = $id;
                    """;
                markNotified.Parameters.AddWithValue("$id", entry.Id);
                markNotified.Parameters.AddWithValue("$now", nowIso);
                markNotified.ExecuteNonQuery();

                notifications.Add(new ReminderNotification(entry.Id, entry.Channel, entry.Company, entry.Person));
            }
        }

        tx.Commit();
        return notifications;
    }

    // --- Prompts ---

    public List<PromptTemplate> GetPrompts()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, key, label, system_prompt, user_prompt_template,
                   default_system_prompt, default_user_prompt_template, max_chars, updated_at
            FROM prompt_templates
            ORDER BY id ASC;
            """;
        var list = new List<PromptTemplate>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(ReadPrompt(reader));
        }
        return list;
    }

    public PromptTemplate? GetPromptByKey(string key)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, key, label, system_prompt, user_prompt_template,
                   default_system_prompt, default_user_prompt_template, max_chars, updated_at
            FROM prompt_templates WHERE key = $key;
            """;
        cmd.Parameters.AddWithValue("$key", key);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadPrompt(reader) : null;
    }

    public PromptTemplate? UpdatePrompt(string key, PromptUpdateRequest req)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE prompt_templates
            SET system_prompt = $sys,
                user_prompt_template = $usr,
                updated_at = $now
            WHERE key = $key;
            """;
        cmd.Parameters.AddWithValue("$key", key);
        cmd.Parameters.AddWithValue("$sys", req.SystemPrompt.Trim());
        cmd.Parameters.AddWithValue("$usr", req.UserPromptTemplate.Trim());
        cmd.Parameters.AddWithValue("$now", UtcNowIso());
        if (cmd.ExecuteNonQuery() == 0) return null;
        return GetPromptByKey(key);
    }

    public PromptTemplate? ResetPrompt(string key)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE prompt_templates
            SET system_prompt = default_system_prompt,
                user_prompt_template = default_user_prompt_template,
                updated_at = $now
            WHERE key = $key;
            """;
        cmd.Parameters.AddWithValue("$key", key);
        cmd.Parameters.AddWithValue("$now", UtcNowIso());
        if (cmd.ExecuteNonQuery() == 0) return null;
        return GetPromptByKey(key);
    }

    private static PromptTemplate ReadPrompt(SqliteDataReader r) => new(
        Id: r.GetInt64(0),
        Key: r.GetString(1),
        Label: r.GetString(2),
        SystemPrompt: r.GetString(3),
        UserPromptTemplate: r.GetString(4),
        DefaultSystemPrompt: r.GetString(5),
        DefaultUserPromptTemplate: r.GetString(6),
        MaxChars: r.IsDBNull(7) ? null : r.GetInt32(7),
        UpdatedAt: r.GetString(8));

    // --- Settings ---

    public SettingsData GetSettings()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT key, value FROM settings;";
        var map = new Dictionary<string, string>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            map[reader.GetString(0)] = reader.GetString(1);
        }

        return new SettingsData(
            MyBio: map.GetValueOrDefault("my_bio", ""),
            Provider: map.GetValueOrDefault("provider", "openai"),
            ApiBaseUrl: map.GetValueOrDefault("api_base_url", "https://api.openai.com/v1"),
            Model: map.GetValueOrDefault("model", "gpt-4o-mini"),
            ApiKey: map.GetValueOrDefault("api_key", ""),
            DefaultReminderDays: int.TryParse(map.GetValueOrDefault("default_reminder_days", "3"), out var d) && d > 0 ? d : 3);
    }

    public SettingsData SaveSettings(SettingsData s)
    {
        using var conn = OpenConnection();
        var pairs = new Dictionary<string, string>
        {
            ["my_bio"] = s.MyBio ?? "",
            ["provider"] = string.IsNullOrWhiteSpace(s.Provider) ? "openai" : s.Provider.Trim(),
            ["api_base_url"] = string.IsNullOrWhiteSpace(s.ApiBaseUrl) ? "https://api.openai.com/v1" : s.ApiBaseUrl.Trim().TrimEnd('/'),
            ["model"] = string.IsNullOrWhiteSpace(s.Model) ? "gpt-4o-mini" : s.Model.Trim(),
            ["api_key"] = (s.ApiKey ?? "").Trim(),
            ["default_reminder_days"] = (s.DefaultReminderDays > 0 ? s.DefaultReminderDays : 3).ToString()
        };

        foreach (var kv in pairs)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO settings (key, value) VALUES ($k, $v)
                ON CONFLICT(key) DO UPDATE SET value = excluded.value;
                """;
            cmd.Parameters.AddWithValue("$k", kv.Key);
            cmd.Parameters.AddWithValue("$v", kv.Value);
            cmd.ExecuteNonQuery();
        }

        return GetSettings();
    }
}
