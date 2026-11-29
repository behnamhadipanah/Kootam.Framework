namespace Kootam.Jobs;

/// <summary>
/// One occurrence of a recurring job. The in-process host in <c>Kootam.Jobs</c> runs these types.
/// An application that needs a durable scheduler can host the same types in Hangfire or Quartz.
/// </summary>
public interface IRecurringJob
{
    /// <summary>Stable name used in logs and overlap tracking.</summary>
    string Name { get; }

    /// <summary>Runs a single occurrence.</summary>
    Task ExecuteAsync(CancellationToken cancellationToken);
}
