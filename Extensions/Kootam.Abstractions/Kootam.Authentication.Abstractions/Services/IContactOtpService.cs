using Kootam.Authentication.Abstractions.Enums;
using Kootam.Authentication.Abstractions.Models;

namespace Kootam.Authentication.Abstractions.Services;

public interface IContactOtpService
{
    Task<ContactOtpResult> RequestAsync(
        ContactOtpPurpose purpose,
        string destination,
        CancellationToken cancellationToken = default);

    /// <summary>Requests a code. <paramref name="context"/> supplies IP and device limits. A null context skips those limits.</summary>
    Task<ContactOtpResult> RequestAsync(
        ContactOtpPurpose purpose,
        string destination,
        ContactOtpRequestContext? context,
        CancellationToken cancellationToken = default);

    Task<ContactOtpResult> VerifyAsync(
        ContactOtpPurpose purpose,
        string destination,
        string code,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Verifies a code. <paramref name="context"/> supplies per-IP and per-device limits.
    /// A null context skips those limits.
    /// </summary>
    Task<ContactOtpResult> VerifyAsync(
        ContactOtpPurpose purpose,
        string destination,
        string code,
        ContactOtpVerifyContext? context,
        CancellationToken cancellationToken = default)
        => VerifyAsync(purpose, destination, code, cancellationToken);
}
