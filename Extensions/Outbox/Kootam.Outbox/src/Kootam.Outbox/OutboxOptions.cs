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

    /// <summary>How long a claim is held while a publish is in progress. Default is 120 seconds.</summary>
    public int LeaseSeconds { get; set; } = 120;

    /// <summary>How often processed rows past <see cref="RetentionDays"/> are deleted. Default is 10 minutes.</summary>
    public int RetentionIntervalMinutes { get; set; } = 10;
}
