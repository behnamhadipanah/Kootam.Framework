namespace Kootam.Push;

/// <summary>Sends a push notification to one device token.</summary>
public interface IPushSender
{
    Task SendAsync(PushMessage message, CancellationToken cancellationToken = default);
}
