using Microsoft.Extensions.DependencyInjection;

namespace Kootam.Jobs;

/// <summary>Registers recurring jobs on the host built by <see cref="JobsServiceCollectionExtensions.AddKootamJobs"/>.</summary>
public sealed class KootamJobsBuilder(IServiceCollection services)
{
    /// <summary>The service collection receiving registrations.</summary>
    public IServiceCollection Services { get; } = services;

    /// <summary>
    /// Registers <typeparamref name="TJob"/> as scoped and schedules it on <paramref name="interval"/>.
    /// A tick that starts while the previous run is still executing is skipped.
    /// </summary>
    public KootamJobsBuilder AddRecurring<TJob>(TimeSpan interval, TimeSpan startupDelay = default)
        where TJob : class, IRecurringJob
    {
        if (interval <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(interval), interval, "Interval must be positive.");

        if (startupDelay < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(startupDelay), startupDelay, "Startup delay cannot be negative.");

        Services.AddScoped<TJob>();
        Services.AddSingleton(new RecurringJobRegistration
        {
            JobType = typeof(TJob),
            Interval = interval,
            StartupDelay = startupDelay
        });
        return this;
    }
}
