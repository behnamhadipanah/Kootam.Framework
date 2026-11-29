using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry.Trace;
using Xunit;

namespace Kootam.Utilities.OpenTelemetryRegistration.UnitTest;

public class OpenTelemetryRegistrationTests
{
    [Fact]
    public void AddKootamOpenTelemetry_registers_the_hosted_service()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["OpenTelemetry:ServiceName"] = "kootam-tests",
                ["OpenTelemetry:OtlpEndpoint"] = ""
            })
            .Build();

        var services = new ServiceCollection();
        services.AddKootamOpenTelemetry(configuration);

        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(TracerProvider));
        Assert.Contains(services, descriptor =>
            descriptor.ServiceType == typeof(IHostedService)
            && descriptor.ImplementationType?.Name == "TelemetryHostedService");
    }
}
