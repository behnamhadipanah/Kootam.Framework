using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Kootam.Jobs.UnitTest;

public class RecurringJobRunnerTests
{
    [Fact]
    public async Task TryExecute_runs_the_job()
    {
        var job = new CountingJob();
        var runner = CreateRunner(job);

        var ran = await runner.TryExecuteAsync(typeof(CountingJob), CancellationToken.None);

        Assert.True(ran);
        Assert.Equal(1, job.Runs);
    }

    [Fact]
    public async Task TryExecute_skips_when_the_same_job_is_still_running()
    {
        var job = new BlockingJob();
        var runner = CreateRunner(job);

        var first = runner.TryExecuteAsync(typeof(BlockingJob), CancellationToken.None);
        await job.Started.Task;

        var skipped = await runner.TryExecuteAsync(typeof(BlockingJob), CancellationToken.None);
        job.Release.TrySetResult();
        var ran = await first;

        Assert.True(ran);
        Assert.False(skipped);
        Assert.Equal(1, job.Runs);
    }

    [Fact]
    public async Task TryExecute_logs_a_failure_and_accepts_the_next_run()
    {
        var job = new FailingJob();
        var runner = CreateRunner(job);

        var first = await runner.TryExecuteAsync(typeof(FailingJob), CancellationToken.None);
        var second = await runner.TryExecuteAsync(typeof(FailingJob), CancellationToken.None);

        Assert.True(first);
        Assert.True(second);
        Assert.Equal(2, job.Runs);
    }

    private static RecurringJobRunner CreateRunner<TJob>(TJob job)
        where TJob : class, IRecurringJob
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(job);
        services.AddScoped(_ => job);
        var provider = services.BuildServiceProvider();
        return new RecurringJobRunner(
            provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<ILogger<RecurringJobRunner>>());
    }

    private sealed class CountingJob : IRecurringJob
    {
        public string Name => "counting";

        public int Runs { get; private set; }

        public Task ExecuteAsync(CancellationToken cancellationToken)
        {
            Runs++;
            return Task.CompletedTask;
        }
    }

    private sealed class BlockingJob : IRecurringJob
    {
        public string Name => "blocking";

        public int Runs { get; private set; }

        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task ExecuteAsync(CancellationToken cancellationToken)
        {
            Runs++;
            Started.TrySetResult();
            await Release.Task.WaitAsync(cancellationToken);
        }
    }

    private sealed class FailingJob : IRecurringJob
    {
        public string Name => "failing";

        public int Runs { get; private set; }

        public Task ExecuteAsync(CancellationToken cancellationToken)
        {
            Runs++;
            throw new InvalidOperationException("boom");
        }
    }
}
