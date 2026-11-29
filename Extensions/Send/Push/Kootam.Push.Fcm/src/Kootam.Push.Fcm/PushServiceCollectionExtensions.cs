using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Kootam.Push.Fcm;

public static class PushServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="IPushSender"/> and an in-memory <see cref="IDeviceTokenStore"/>.
    /// Log mode does not call Google. Fcm mode uses the HTTP v1 API.
    /// </summary>
    public static IServiceCollection AddKootamPush(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<FcmOptions>().Bind(configuration.GetSection(FcmOptions.SectionName));
        services.AddHttpClient("fcm");
        services.AddSingleton<IDeviceTokenStore, InMemoryDeviceTokenStore>();
        services.AddSingleton<IFcmAccessTokenProvider, ServiceAccountAccessTokenProvider>();
        services.AddSingleton<IPushSender>(provider =>
        {
            var options = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<FcmOptions>>().Value;
            return options.IsLog
                ? provider.GetRequiredService<LogPushSender>()
                : provider.GetRequiredService<FcmPushSender>();
        });
        services.AddSingleton<LogPushSender>();
        services.AddSingleton<FcmPushSender>();
        return services;
    }
}
