namespace Kootam.Jobs;

/// <summary>Interval and startup delay for one <see cref="IRecurringJob"/> type.</summary>
public sealed class RecurringJobRegistration
{
    /// <summary>Concrete job type resolved from a scope on each tick.</summary>
    public required Type JobType { get; init; }

    /// <summary>Time between ticks. The first tick waits for this interval.</summary>
    public required TimeSpan Interval { get; init; }

    /// <summary>Delay before the timer starts. Default is zero.</summary>
    public TimeSpan StartupDelay { get; init; }
}
