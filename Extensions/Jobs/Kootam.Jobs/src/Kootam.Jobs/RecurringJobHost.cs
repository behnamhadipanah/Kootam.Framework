using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kootam.Jobs;

/// <summary>Runs each <see cref="RecurringJobRegistration"/> on its own timer until the host stops.</summary>
public sealed class RecurringJobHost(
    IOptionsMonitor<JobsOptions> options,
    IEnumerable<RecurringJobRegistration> registrations,
    RecurringJobRunner runner,
    ILogger<RecurringJobHost> logger) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.CurrentValue.Enabled)
        {
            logger.LogInformation("Kootam jobs are disabled.");
            return;
        }

        var loops = registrations.Select(registration => RunAsync(registration, stoppingToken));
        await Task.WhenAll(loops).ConfigureAwait(false);
    }

    private async Task RunAsync(RecurringJobRegistration registration, CancellationToken stoppingToken)
    {
        if (registration.StartupDelay > TimeSpan.Zero)
            await Task.Delay(registration.StartupDelay, stoppingToken).ConfigureAwait(false);

        using var timer = new PeriodicTimer(registration.Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            await runner.TryExecuteAsync(registration.JobType, stoppingToken).ConfigureAwait(false);
    }
}
