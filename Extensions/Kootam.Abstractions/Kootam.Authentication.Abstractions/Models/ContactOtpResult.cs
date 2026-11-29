using Kootam.Authentication.Abstractions.Enums;

namespace Kootam.Authentication.Abstractions.Models;

public sealed record ContactOtpResult(ContactOtpStatus Status, string? Destination)
{
    public bool Succeeded => Status == ContactOtpStatus.Success;

    /// <summary>How long the caller should wait before retrying a cooldown or rate limit.</summary>
    public TimeSpan? RetryAfter { get; init; }

    public static ContactOtpResult Success(string destination) => new(ContactOtpStatus.Success, destination);

    public static ContactOtpResult Fail(ContactOtpStatus status) => new(status, null);

    public static ContactOtpResult Fail(ContactOtpStatus status, TimeSpan? retryAfter) => new(status, null) { RetryAfter = retryAfter };
}
