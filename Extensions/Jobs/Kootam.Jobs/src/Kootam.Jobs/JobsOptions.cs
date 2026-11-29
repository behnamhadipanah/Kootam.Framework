namespace Kootam.Jobs;

/// <summary>In-process job host settings. Section name is <c>Jobs</c>.</summary>
public sealed class JobsOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Jobs";

    /// <summary>When false, <see cref="RecurringJobHost"/> does not run registrations. Default is true.</summary>
    public bool Enabled { get; set; } = true;
}
