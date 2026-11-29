using Kootam.Authentication.Abstractions.Models;

namespace Kootam.Authentication.Abstractions.Services;

public interface IRefreshTokenService<TUserKey>
{
    Task StoreAsync(RefreshToken<TUserKey> refreshToken,CancellationToken cancellationToken = default);

    Task RevokeAsync(string refreshToken,CancellationToken cancellationToken = default);

    Task<RefreshToken<TUserKey>?> FindAsync(string refreshToken,CancellationToken cancellationToken = default);
    Task RotateAsync(RefreshToken<TUserKey> oldToken,RefreshToken<TUserKey> newToken, CancellationToken cancellationToken = default);

    /// <summary>Revokes every refresh token for the user. Stores that do not support it throw <see cref="NotSupportedException"/>.</summary>
    Task RevokeAllForUserAsync(TUserKey userId, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("RevokeAllForUserAsync is not supported by this refresh-token store.");

    /// <summary>Lists tokens that are not revoked and not expired.</summary>
    Task<IReadOnlyList<RefreshToken<TUserKey>>> ListActiveAsync(TUserKey userId, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("ListActiveAsync is not supported by this refresh-token store.");
}