using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Kootam.Jobs;

/// <summary>Registers the in-process recurring job host.</summary>
public static class JobsServiceCollectionExtensions
{
    /// <summary>
    /// Binds the <c>Jobs</c> section and starts <see cref="RecurringJobHost"/>.
    /// Chain <see cref="KootamJobsBuilder.AddRecurring{TJob}"/> for each job.
    /// </summary>
    public static KootamJobsBuilder AddKootamJobs(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<JobsOptions>().Bind(configuration.GetSection(JobsOptions.SectionName));
        services.AddSingleton<RecurringJobRunner>();
        services.AddHostedService<RecurringJobHost>();
        return new KootamJobsBuilder(services);
    }
}
