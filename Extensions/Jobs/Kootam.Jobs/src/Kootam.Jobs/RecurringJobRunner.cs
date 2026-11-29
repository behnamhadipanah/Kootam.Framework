using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Kootam.Jobs;

/// <summary>
/// Runs one job occurrence and skips the call when that job type is already running.
/// A failure inside the job is logged and does not propagate.
/// </summary>
public sealed class RecurringJobRunner(IServiceScopeFactory scopeFactory, ILogger<RecurringJobRunner> logger)
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Type, SemaphoreSlim> gates = new();

    /// <summary>
    /// Resolves <paramref name="jobType"/> and runs it.
    /// Returns <see langword="false"/> when an earlier run of the same type still holds the gate.
    /// </summary>
    public async Task<bool> TryExecuteAsync(Type jobType, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(jobType);

        var gate = gates.GetOrAdd(jobType, static _ => new SemaphoreSlim(1, 1));
        if (!await gate.WaitAsync(TimeSpan.Zero, cancellationToken).ConfigureAwait(false))
            return false;

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var job = (IRecurringJob)scope.ServiceProvider.GetRequiredService(jobType);
            try
            {
                await job.ExecuteAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Recurring job {JobName} failed.", job.Name);
            }

            return true;
        }
        finally
        {
            gate.Release();
        }
    }
}
