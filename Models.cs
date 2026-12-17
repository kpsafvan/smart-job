namespace SmartRecrutee;

public sealed record OutreachEntry(
    long Id,
    string Channel,
    string Company,
    string PersonName,
    string PersonRole,
    string ContactInfo,
    string JobTitle,
    string Subject,
    string MessageBody,
    string Status,
    string SentAt,
    int ReminderDays,
    string ReminderAt,
    string? NotifiedAt,
    string CreatedAt,
    string UpdatedAt);

public sealed record OutreachRequest(
    string Channel,
    string Company,
    string PersonName,
    string? PersonRole,
    string? ContactInfo,
    string? JobTitle,
    string? Subject,
    string? MessageBody,
    string? Status,
    string? SentAt,
    int? ReminderDays);

public sealed record OutreachStatusRequest(
    string Status,
    int? ReminderDays);

public sealed record TodoItem(
    long Id,
    long? OutreachId,
    string Title,
    string Notes,
    string Category,
    string? Company,
    string? PersonName,
    string? ContactInfo,
    string? OriginalSubject,
    string? OriginalMessage,
    string DueAt,
    bool IsCompleted,
    string? CompletedAt,
    string CreatedAt);

public sealed record TodoCreateRequest(
    string Title,
    string? Notes,
    string? DueAt);

public sealed record TodoCompleteRequest(
    string? OutreachStatus,
    int? FollowUpDays);

public sealed record SnoozeRequest(
    int Days);

public sealed record PromptTemplate(
    long Id,
    string Key,
    string Label,
    string SystemPrompt,
    string UserPromptTemplate,
    string DefaultSystemPrompt,
    string DefaultUserPromptTemplate,
    int? MaxChars,
    string UpdatedAt);

public sealed record PromptUpdateRequest(
    string SystemPrompt,
    string UserPromptTemplate);

public sealed record AiGenerateRequest(
    string Mode,
    string Company,
    string PersonName,
    string? PersonRole,
    string? JobTitle,
    string? ExtraContext,
    string? Tone);

public sealed record AiGenerateResponse(
    string Output,
    string? Subject,
    string? Body,
    int CharCount,
    int? MaxChars,
    string ProviderUsed,
    string FilledPrompt,
    string? Warning);

public sealed record SettingsData(
    string MyBio,
    string Provider,
    string ApiBaseUrl,
    string Model,
    string ApiKey,
    int DefaultReminderDays);

public sealed record ReminderNotification(
    long OutreachId,
    string Channel,
    string Company,
    string PersonName);
