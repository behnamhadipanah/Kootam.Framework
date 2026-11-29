using Kootam.MessageBroker.RabbitMQ.Connection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Kootam.MessageBroker.RabbitMQ.HealthChecks;

/// <summary>Checks that the process can open its RabbitMQ connection.</summary>
public sealed class RabbitMqHealthCheck(RabbitMqConnection connection) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var connected = await connection.TryConnectAsync(cancellationToken);
            return connected && connection.IsConnected
                ? HealthCheckResult.Healthy("RabbitMQ connection is open.")
                : HealthCheckResult.Unhealthy("RabbitMQ connection is closed.");
        }
        catch (Exception exception)
        {
            return HealthCheckResult.Unhealthy("RabbitMQ connection failed.", exception);
        }
    }
}
