namespace Kootam.Authentication.Abstractions.Models;

/// <summary>Facts the login policy uses to choose OTP or password.</summary>
public sealed record LoginContext(
    string UserId,
    string DeviceId,
    bool HasEverCompletedOtp,
    bool PasswordRecentlyReset,
    bool PhoneRecentlyChanged);
