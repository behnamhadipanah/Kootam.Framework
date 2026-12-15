using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kootam.Payments.Flonixo;

/// <summary>Registers the Flonixo client and webhook receiver.</summary>
public static class FlonixoServiceCollectionExtensions
{
    /// <summary>The name of the <see cref="HttpClient"/> the Flonixo client uses.</summary>
    public const string HttpClientName = "flonixo";

    /// <summary>
    /// Binds <see cref="FlonixoOptions"/> from the <c>Flonixo</c> section and registers a singleton
    /// <see cref="FlonixoClient"/> (on a named <see cref="HttpClient"/>) and <see cref="FlonixoWebhookReceiver"/>.
    /// Deprecation notices from the API are logged as warnings.
    /// </summary>
    public static IServiceCollection AddKootamFlonixo(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return services.AddKootamFlonixo(options => configuration.GetSection(FlonixoOptions.SectionName).Bind(options));
    }

    /// <summary>Same as <see cref="AddKootamFlonixo(IServiceCollection, IConfiguration)"/>, with the options set in code.</summary>
    public static IServiceCollection AddKootamFlonixo(this IServiceCollection services, Action<FlonixoOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        services.AddOptions<FlonixoOptions>().Configure(configure);
        services.AddHttpClient(HttpClientName, (provider, http) =>
            http.Timeout = provider.GetRequiredService<IOptions<FlonixoOptions>>().Value.Timeout);
        services.AddSingleton(provider =>
        {
            var options = provider.GetRequiredService<IOptions<FlonixoOptions>>().Value;
            var logger = provider.GetService<ILoggerFactory>()?.CreateLogger<FlonixoClient>();
            var http = provider.GetRequiredService<IHttpClientFactory>().CreateClient(HttpClientName);
            return new FlonixoClient(
                options.ToClientOptions(notice => logger?.LogWarning(
                    "Flonixo path {Path} is deprecated; sunset {Sunset}. {Link}", notice.Path, notice.Sunset, notice.Link)),
                http);
        });
        services.AddSingleton<FlonixoWebhookReceiver>();
        return services;
    }
}
