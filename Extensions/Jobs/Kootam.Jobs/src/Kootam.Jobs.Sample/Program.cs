using Kootam.Jobs;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddKootamJobs(builder.Configuration)
    .AddRecurring<HeartbeatJob>(TimeSpan.FromSeconds(5));

await builder.Build().RunAsync();

/// <summary>Writes a log line on each tick. No external scheduler is required.</summary>
public sealed class HeartbeatJob(ILogger<HeartbeatJob> logger) : IRecurringJob
{
    /// <inheritdoc />
    public string Name => "heartbeat";

    /// <inheritdoc />
    public Task ExecuteAsync(CancellationToken cancellationToken)
    {
        logger.LogInformation("Heartbeat at {UtcNow:o}", DateTime.UtcNow);
        return Task.CompletedTask;
    }
}
