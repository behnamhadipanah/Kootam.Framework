using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kootam.Push.Fcm;

/// <summary>Sends through the FCM HTTP v1 API and drops tokens Google reports as invalid.</summary>
public sealed class FcmPushSender : IPushSender
{
    private readonly IHttpClientFactory httpClientFactory;
    private readonly IFcmAccessTokenProvider accessTokens;
    private readonly IDeviceTokenStore tokens;
    private readonly FcmOptions options;
    private readonly ILogger<FcmPushSender> logger;

    public FcmPushSender(
        IHttpClientFactory httpClientFactory,
        IFcmAccessTokenProvider accessTokens,
        IDeviceTokenStore tokens,
        IOptions<FcmOptions> options,
        ILogger<FcmPushSender> logger)
    {
        this.httpClientFactory = httpClientFactory;
        this.accessTokens = accessTokens;
        this.tokens = tokens;
        this.options = options.Value;
        this.logger = logger;
    }

    public async Task SendAsync(PushMessage message, CancellationToken cancellationToken = default)
    {
        var accessToken = await accessTokens.GetAccessTokenAsync(cancellationToken);
        var body = JsonSerializer.Serialize(new
        {
            message = new
            {
                token = message.DeviceToken,
                notification = new { title = message.Title, body = message.Body },
                data = message.Data,
                android = new { priority = message.Priority == PushPriority.High ? "HIGH" : "NORMAL" }
            }
        });

        var client = httpClientFactory.CreateClient("fcm");
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"https://fcm.googleapis.com/v1/projects/{options.ProjectId}/messages:send")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await client.SendAsync(request, cancellationToken);
        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
        if (response.IsSuccessStatusCode)
            return;

        if (IsInvalidToken(response.StatusCode, responseBody))
        {
            await tokens.RemoveTokenAsync(message.DeviceToken, cancellationToken);
            logger.LogWarning("Removed an invalid FCM device token. Status={Status}", (int)response.StatusCode);
            return;
        }

        throw new InvalidOperationException($"FCM rejected the notification with status {(int)response.StatusCode}.");
    }

    internal static bool IsInvalidToken(System.Net.HttpStatusCode status, string body)
    {
        if (status == System.Net.HttpStatusCode.NotFound)
            return true;

        return body.Contains("UNREGISTERED", StringComparison.OrdinalIgnoreCase)
            || body.Contains("registration token", StringComparison.OrdinalIgnoreCase);
    }
}
