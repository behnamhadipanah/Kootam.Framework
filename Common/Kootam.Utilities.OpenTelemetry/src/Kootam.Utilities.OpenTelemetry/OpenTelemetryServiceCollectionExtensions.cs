using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Kootam.Utilities.OpenTelemetryRegistration;

/// <summary>Registers OpenTelemetry traces and metrics for a Kootam host.</summary>
public static class OpenTelemetryServiceCollectionExtensions
{
    /// <summary>
    /// Binds the <c>OpenTelemetry</c> section and registers ASP.NET Core, HTTP, and EF Core instrumentation.
    /// <see cref="OpenTelemetryOptions.ServiceName"/> is required.
    /// An empty <see cref="OpenTelemetryOptions.OtlpEndpoint"/> leaves the providers without an exporter.
    /// </summary>
    public static IServiceCollection AddKootamOpenTelemetry(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var settings = new OpenTelemetryOptions();
        configuration.GetSection(OpenTelemetryOptions.SectionName).Bind(settings);
        services.AddOptions<OpenTelemetryOptions>().Bind(configuration.GetSection(OpenTelemetryOptions.SectionName));

        if (string.IsNullOrWhiteSpace(settings.ServiceName))
            throw new InvalidOperationException("OpenTelemetry:ServiceName is required.");

        var endpoint = string.IsNullOrWhiteSpace(settings.OtlpEndpoint) ? null : new Uri(settings.OtlpEndpoint);

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(settings.ServiceName))
            .WithTracing(tracing =>
            {
                if (settings.EnableAspNetCore)
                    tracing.AddAspNetCoreInstrumentation();

                if (settings.EnableHttpClient)
                    tracing.AddHttpClientInstrumentation();

                if (settings.EnableEntityFramework)
                    tracing.AddEntityFrameworkCoreInstrumentation();

                if (endpoint is not null)
                    tracing.AddOtlpExporter(exporter => exporter.Endpoint = endpoint);
            })
            .WithMetrics(metrics =>
            {
                if (settings.EnableAspNetCore)
                    metrics.AddAspNetCoreInstrumentation();

                if (settings.EnableHttpClient)
                    metrics.AddHttpClientInstrumentation();

                if (endpoint is not null)
                    metrics.AddOtlpExporter(exporter => exporter.Endpoint = endpoint);
            });

        return services;
    }
}
