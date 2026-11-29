using Microsoft.Extensions.Logging;

namespace Kootam.Push.Fcm;

/// <summary>Writes the notification instead of calling Google. Does not log the device token.</summary>
public sealed class LogPushSender(ILogger<LogPushSender> logger) : IPushSender
{
    public Task SendAsync(PushMessage message, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        logger.LogInformation(
            "Push logged instead of delivered. Title={Title} BodyLength={BodyLength} Priority={Priority}",
            message.Title,
            message.Body.Length,
            message.Priority);
        return Task.CompletedTask;
    }
}
