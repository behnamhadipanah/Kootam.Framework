namespace Kootam.Outbox;

/// <summary>Outbox publisher settings. Section name is <c>Outbox</c>.</summary>
public sealed class OutboxOptions
{
    public const string SectionName = "Outbox";

    public int BatchSize { get; set; } = 50;

    public int PollIntervalMs { get; set; } = 500;

    public int MaxAttempts { get; set; } = 10;

    public string Exchange { get; set; } = "events";

    public int RetentionDays { get; set; } = 7;
}
