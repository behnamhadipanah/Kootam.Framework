using System.Text.Json;
using System.Text.Json.Serialization;
using Kootam.Authentication.Abstractions.Models;
using Kootam.Authentication.Abstractions.Options;
using Kootam.Authentication.Abstractions.Services;
using Kootam.Caching.Redis.Context;
using Kootam.Caching.Redis.Repository;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Kootam.Authentication.Redis.Services;

/// <summary>
/// Redis refresh-token store. Keys are literal <c>auth:refresh:{token}</c> values with user and family sets.
/// Rotation is a compare-and-set script. A repeat inside <c>RefreshTokens:ReuseLeewaySeconds</c> returns the child already issued.
/// </summary>
public sealed class RedisRefreshTokenService<TUserKey>(
    IRedisRepository redis,
    IRedisContext redisContext,
    IOptions<RefreshTokensOptions> options,
    TimeProvider timeProvider,
    ILogger<RedisRefreshTokenService<TUserKey>> logger) : IRefreshTokenService<TUserKey>
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly RefreshTokensOptions settings = options.Value;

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

        stored.Revoked = timeProvider.GetUtcNow().UtcDateTime;
        await PersistAsync(stored);
    }

    public Task<RefreshToken<TUserKey>?> FindAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return redis.GetAsync<RefreshToken<TUserKey>>(TokenKey(refreshToken));
    }

    public async Task<RefreshToken<TUserKey>> RotateAsync(RefreshToken<TUserKey> oldToken, RefreshToken<TUserKey> newToken, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var leeway = Math.Max(0, settings.ReuseLeewaySeconds);

        for (var attempt = 0; attempt < 3; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var raw = await redis.GetAsync(TokenKey(oldToken.Token));
            if (string.IsNullOrEmpty(raw))
                throw new InvalidOperationException("Refresh token not found.");

            var stored = JsonSerializer.Deserialize<RefreshToken<TUserKey>>(raw, JsonOptions)
                ?? throw new InvalidOperationException("Refresh token not found.");

            if (!string.IsNullOrWhiteSpace(stored.DeviceId)
                && !string.Equals(stored.DeviceId, oldToken.DeviceId, StringComparison.Ordinal))
                throw new InvalidOperationException("Refresh token device mismatch.");

            var now = timeProvider.GetUtcNow().UtcDateTime;
            if (stored.Revoked is not null)
                return await AnswerReuseAsync(stored, now, leeway, cancellationToken);

            var familyId = stored.FamilyId ?? newToken.FamilyId ?? Guid.NewGuid();
            stored.FamilyId = familyId;
            stored.Revoked = now;
            stored.ReplacedByToken = newToken.Token;
            stored.RevokedByIp = oldToken.RevokedByIp;
            newToken.FamilyId = familyId;
            newToken.DeviceId ??= stored.DeviceId;
            newToken.UserAgent ??= stored.UserAgent;

            var nowMs = new DateTimeOffset(DateTime.SpecifyKind(now, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
            var marker = nowMs + "|" + newToken.Token;
            var oldTtl = TtlMilliseconds(stored.Expires, now);
            var newTtl = TtlMilliseconds(newToken.Expires, now);
            var markerTtl = oldTtl == 0 ? 0 : Math.Max(oldTtl, leeway * 1000L);
            var status = await CompareAndSetAsync(
                oldToken.Token,
                newToken.Token,
                stored.UserId,
                familyId,
                raw,
                JsonSerializer.Serialize(stored, JsonOptions),
                JsonSerializer.Serialize(newToken, JsonOptions),
                marker,
                oldTtl,
                newTtl,
                markerTtl);

            if (status == "rotated")
                return newToken;

            if (status == "missing")
                throw new InvalidOperationException("Refresh token not found.");
        }

        throw new InvalidOperationException("Refresh token rotation conflicted.");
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

    private async Task<RefreshToken<TUserKey>> AnswerReuseAsync(
        RefreshToken<TUserKey> stored,
        DateTime utcNow,
        int leewaySeconds,
        CancellationToken cancellationToken)
    {
        var marker = await redis.GetAsync(MarkerKey(stored.Token));
        if (TryReadMarker(marker, out var rotatedAtMs, out var replacement))
        {
            var rotatedAt = DateTimeOffset.FromUnixTimeMilliseconds(rotatedAtMs).UtcDateTime;
            if (RefreshTokenReuse.IsWithinLeeway(rotatedAt, utcNow, leewaySeconds))
            {
                var child = await FindAsync(replacement, cancellationToken);
                if (child is not null)
                    return child;
            }
        }
        else if (stored.ReplacedByToken is not null
            && stored.Revoked is not null
            && RefreshTokenReuse.IsWithinLeeway(stored.Revoked.Value, utcNow, leewaySeconds))
        {
            var child = await FindAsync(stored.ReplacedByToken, cancellationToken);
            if (child is not null)
                return child;
        }

        await RevokeFamilyAsync(stored);
        logger.LogWarning(
            "Refresh token reuse detected for user {UserId}. Family {FamilyId} was revoked.",
            stored.UserId,
            stored.FamilyId);
        throw new InvalidOperationException("Refresh token reuse detected.");
    }

    private async Task<string> CompareAndSetAsync(
        string oldToken,
        string newTokenValue,
        TUserKey userId,
        Guid familyId,
        string expectedRaw,
        string revokedRaw,
        string newRaw,
        string marker,
        long oldTtlMs,
        long newTtlMs,
        long markerTtlMs)
    {
        var db = redisContext.GetDatabase();
        var result = await db.ScriptEvaluateAsync(
            RefreshRotationScript.CompareAndSet,
            new RedisKey[]
            {
                TokenKey(oldToken),
                TokenKey(newTokenValue),
                MarkerKey(oldToken),
                UserKey(userId),
                FamilyKey(familyId)
            },
            new RedisValue[]
            {
                expectedRaw,
                revokedRaw,
                newRaw,
                marker,
                newTokenValue,
                oldTtlMs,
                newTtlMs,
                markerTtlMs,
                oldToken
            });

        var values = (RedisResult[])result!;
        return values[0].ToString();
    }

    private async Task PersistAsync(RefreshToken<TUserKey> token)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var ttl = token.Expires > now ? token.Expires - now : (TimeSpan?)null;
        await redis.SetAsync(TokenKey(token.Token), token, ttl);
        await redis.SetAddAsync(UserKey(token.UserId), token.Token);
        if (token.FamilyId is Guid familyId)
            await redis.SetAddAsync(FamilyKey(familyId), token.Token);
    }

    private async Task RevokeFamilyAsync(RefreshToken<TUserKey> stored)
    {
        if (stored.FamilyId is not Guid familyId)
        {
            stored.Revoked ??= timeProvider.GetUtcNow().UtcDateTime;
            await PersistAsync(stored);
            return;
        }

        foreach (var token in await redis.SetMembersAsync(FamilyKey(familyId)))
        {
            var member = await redis.GetAsync<RefreshToken<TUserKey>>(TokenKey(token));
            if (member is null)
                continue;

            member.Revoked ??= timeProvider.GetUtcNow().UtcDateTime;
            await PersistAsync(member);
        }
    }

    private static bool TryReadMarker(string? marker, out long unixMilliseconds, out string replacement)
    {
        unixMilliseconds = 0;
        replacement = string.Empty;
        if (string.IsNullOrEmpty(marker))
            return false;

        var separator = marker.IndexOf('|');
        if (separator <= 0 || separator >= marker.Length - 1)
            return false;

        if (!long.TryParse(marker[..separator], out unixMilliseconds))
            return false;

        replacement = marker[(separator + 1)..];
        return true;
    }

    private static long TtlMilliseconds(DateTime expires, DateTime utcNow)
    {
        if (expires <= utcNow)
            return 0;

        var milliseconds = (expires - utcNow).TotalMilliseconds;
        return milliseconds >= long.MaxValue ? long.MaxValue : (long)milliseconds;
    }

    private static string TokenKey(string token) => $"auth:refresh:{token}";

    private static string MarkerKey(string token) => $"auth:refresh-rotated:{token}";

    private static string UserKey(TUserKey userId) => $"auth:refresh-user:{userId}";

    private static string FamilyKey(Guid familyId) => $"auth:refresh-family:{familyId:N}";
}
