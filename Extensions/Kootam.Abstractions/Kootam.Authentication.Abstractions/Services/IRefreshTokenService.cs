using Kootam.Authentication.Abstractions.Models;

namespace Kootam.Authentication.Abstractions.Services;

public interface IRefreshTokenService<TUserKey>
{
    Task StoreAsync(RefreshToken<TUserKey> refreshToken,CancellationToken cancellationToken = default);

    Task RevokeAsync(string refreshToken,CancellationToken cancellationToken = default);

    Task<RefreshToken<TUserKey>?> FindAsync(string refreshToken,CancellationToken cancellationToken = default);
    /// <summary>
    /// Rotates <paramref name="oldToken"/> to <paramref name="newToken"/>.
    /// Returns the refresh token that is current after the call.
    /// Inside the reuse leeway that is the child already issued for <paramref name="oldToken"/>, not a second child.
    /// </summary>
    Task<RefreshToken<TUserKey>> RotateAsync(RefreshToken<TUserKey> oldToken,RefreshToken<TUserKey> newToken, CancellationToken cancellationToken = default);

    /// <summary>Revokes every refresh token for the user. Stores that do not support it throw <see cref="NotSupportedException"/>.</summary>
    Task RevokeAllForUserAsync(TUserKey userId, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("RevokeAllForUserAsync is not supported by this refresh-token store.");

    /// <summary>Lists tokens that are not revoked and not expired.</summary>
    Task<IReadOnlyList<RefreshToken<TUserKey>>> ListActiveAsync(TUserKey userId, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("ListActiveAsync is not supported by this refresh-token store.");
}