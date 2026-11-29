using Kootam.Authentication.Abstractions.Models;

namespace Kootam.Authentication.Abstractions.Services;

/// <summary>
/// Sets and checks passwords. The hash lives in the application's user table through <see cref="IPasswordHashStore"/>.
/// <see cref="SetPasswordAsync"/> requires a grant from <see cref="IOtpGrantStore"/>.
/// </summary>
public interface IPasswordCredentialService
{
    Task<CredentialResult> SetPasswordAsync(string userId, string password, CancellationToken cancellationToken = default);

    Task<CredentialResult> ChangePasswordAsync(string userId, string oldPassword, string newPassword, CancellationToken cancellationToken = default);

    Task<PasswordVerifyResult> VerifyAsync(string userId, string password, CancellationToken cancellationToken = default);
}
