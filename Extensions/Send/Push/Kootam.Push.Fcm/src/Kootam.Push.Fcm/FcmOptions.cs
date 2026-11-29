namespace Kootam.Push.Fcm;

/// <summary>FCM settings. <c>Mode</c> is <c>Log</c> or <c>Fcm</c>. Section name is <c>Fcm</c>.</summary>
public sealed class FcmOptions
{
    public const string SectionName = "Fcm";

    public string Mode { get; set; } = "Log";

    public string ProjectId { get; set; } = string.Empty;

    /// <summary>Service-account JSON used for the HTTP v1 OAuth token. Required when <see cref="Mode"/> is Fcm.</summary>
    public string ServiceAccountJson { get; set; } = string.Empty;

    public bool IsLog => string.Equals(Mode, "Log", StringComparison.OrdinalIgnoreCase);
}
