using Kootam.Authentication.Abstractions.Models;
using Kootam.Authentication.Abstractions.Services;

namespace Kootam.Authentication.Credentials;

/// <summary>
/// Allows a password only after OTP has been completed, the device is trusted, and the password and phone are not recently changed.
/// </summary>
public sealed class DefaultLoginPolicy(ITrustedDeviceStore devices) : ILoginPolicy
{
    public LoginRequirement Evaluate(LoginContext context)
    {
        if (!context.HasEverCompletedOtp || context.PasswordRecentlyReset || context.PhoneRecentlyChanged)
            return LoginRequirement.Otp;

        var trusted = devices.IsTrustedAsync(context.UserId, context.DeviceId).GetAwaiter().GetResult();
        return trusted ? LoginRequirement.PasswordAllowed : LoginRequirement.Otp;
    }
}
