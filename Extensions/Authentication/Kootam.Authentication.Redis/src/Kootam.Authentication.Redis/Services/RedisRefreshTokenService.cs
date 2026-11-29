using Kootam.Authentication.Abstractions.Models;
using Kootam.Authentication.Abstractions.Services;
using Kootam.Caching.Redis.Repository;
using Microsoft.Extensions.Logging;

namespace Kootam.Authentication.Redis.Services;

/// <summary>Redis refresh-token store. Keys are <c>auth:refresh:{token}</c> with user and family sets.</summary>
public sealed class RedisRefreshTokenService<TUserKey>(
    IRedisRepository redis,
    ILogger<RedisRefreshTokenService<TUserKey>> logger) : IRefreshTokenService<TUserKey>
{
    public async Task StoreAsync(RefreshToken<TUserKey> refreshToken, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await PersistAsync(refreshToken);
    }

    public async Task RevokeAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var stored = await FindAsync(refreshToken, cancellationToken);
        if (stored is null)
            return;

        stored.Revoked = DateTime.UtcNow;
        await PersistAsync(stored);
    }

    public Task<RefreshToken<TUserKey>?> FindAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return redis.GetAsync<RefreshToken<TUserKey>>(TokenKey(refreshToken));
    }

    public async Task RotateAsync(RefreshToken<TUserKey> oldToken, RefreshToken<TUserKey> newToken, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var stored = await FindAsync(oldToken.Token, cancellationToken)
            ?? throw new InvalidOperationException("Refresh token not found.");

        if (!string.IsNullOrWhiteSpace(stored.DeviceId)
            && !string.Equals(stored.DeviceId, oldToken.DeviceId, StringComparison.Ordinal))
            throw new InvalidOperationException("Refresh token device mismatch.");

        if (stored.Revoked is not null)
        {
            await RevokeFamilyAsync(stored);
            logger.LogWarning(
                "Refresh token reuse detected for user {UserId}. Family {FamilyId} was revoked.",
                stored.UserId,
                stored.FamilyId);
            throw new InvalidOperationException("Refresh token reuse detected.");
        }

        var familyId = stored.FamilyId ?? newToken.FamilyId ?? Guid.NewGuid();
        stored.FamilyId = familyId;
        stored.Revoked = DateTime.UtcNow;
        stored.ReplacedByToken = newToken.Token;
        stored.RevokedByIp = oldToken.RevokedByIp;
        newToken.FamilyId = familyId;
        newToken.DeviceId ??= stored.DeviceId;
        newToken.UserAgent ??= stored.UserAgent;
        await PersistAsync(stored);
        await PersistAsync(newToken);
    }

    public async Task RevokeAllForUserAsync(TUserKey userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        foreach (var token in await redis.SetMembersAsync(UserKey(userId)))
            await RevokeAsync(token, cancellationToken);
    }

    public async Task<IReadOnlyList<RefreshToken<TUserKey>>> ListActiveAsync(TUserKey userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var active = new List<RefreshToken<TUserKey>>();
        foreach (var token in await redis.SetMembersAsync(UserKey(userId)))
        {
            var stored = await FindAsync(token, cancellationToken);
            if (stored is { IsActive: true })
                active.Add(stored);
        }

        return active;
    }

    private async Task PersistAsync(RefreshToken<TUserKey> token)
    {
        var ttl = token.Expires > DateTime.UtcNow ? token.Expires - DateTime.UtcNow : (TimeSpan?)null;
        await redis.SetAsync(TokenKey(token.Token), token, ttl);
        await redis.SetAddAsync(UserKey(token.UserId), token.Token);
        if (token.FamilyId is Guid familyId)
            await redis.SetAddAsync(FamilyKey(familyId), token.Token);
    }

    private async Task RevokeFamilyAsync(RefreshToken<TUserKey> stored)
    {
        if (stored.FamilyId is not Guid familyId)
        {
            stored.Revoked ??= DateTime.UtcNow;
            await PersistAsync(stored);
            return;
        }

        foreach (var token in await redis.SetMembersAsync(FamilyKey(familyId)))
        {
            var member = await redis.GetAsync<RefreshToken<TUserKey>>(TokenKey(token));
            if (member is null)
                continue;

            member.Revoked ??= DateTime.UtcNow;
            await PersistAsync(member);
        }
    }

    private static string TokenKey(string token) => $"auth:refresh:{token}";

    private static string UserKey(TUserKey userId) => $"auth:refresh-user:{userId}";

    private static string FamilyKey(Guid familyId) => $"auth:refresh-family:{familyId:N}";
}
