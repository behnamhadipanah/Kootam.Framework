namespace Kootam.Sms;

/// <summary>Circuit breaker settings for <see cref="FallbackSmsOtpSender"/>. Section: <c>Sms:Fallback</c>.</summary>
public sealed class SmsFallbackOptions
{
    public const string SectionName = "Sms:Fallback";

    /// <summary>Consecutive failures that open a provider.</summary>
    public int FailuresBeforeOpen { get; set; } = 3;

    /// <summary>Seconds a provider stays open before it is tried again.</summary>
    public int OpenSeconds { get; set; } = 30;
}
