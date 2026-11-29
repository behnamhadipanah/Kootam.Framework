namespace Kootam.Push;

/// <summary>How quickly the platform should deliver a notification.</summary>
public enum PushPriority
{
    Normal = 0,
    High = 1
}

/// <summary>One notification for a single device token.</summary>
public sealed record PushMessage(
    string DeviceToken,
    string Title,
    string Body,
    IReadOnlyDictionary<string, string>? Data = null,
    PushPriority Priority = PushPriority.Normal);
