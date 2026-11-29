namespace Kootam.Utilities.OpenTelemetryRegistration;

/// <summary>OpenTelemetry settings. Section name is <c>OpenTelemetry</c>.</summary>
public sealed class OpenTelemetryOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "OpenTelemetry";

    /// <summary>Resource service name. Required.</summary>
    public string ServiceName { get; set; } = "";

    /// <summary>OTLP endpoint. Empty registers traces and metrics with no exporter.</summary>
    public string? OtlpEndpoint { get; set; }

    /// <summary>Instruments incoming ASP.NET Core requests. Default is true.</summary>
    public bool EnableAspNetCore { get; set; } = true;

    /// <summary>Instruments outgoing HTTP calls. Default is true.</summary>
    public bool EnableHttpClient { get; set; } = true;

    /// <summary>Instruments EF Core commands. Default is true.</summary>
    public bool EnableEntityFramework { get; set; } = true;
}
