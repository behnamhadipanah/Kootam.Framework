using System.Collections.Concurrent;
using Kootam.Authentication.Abstractions.Models;
using Kootam.Authentication.Abstractions.Options;
using Kootam.Authentication.Abstractions.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kootam.Authentication.InMemory;

/// <summary>Process-local refresh-token store with device binding and family reuse detection.</summary>
public sealed class InMemoryRefreshTokenService<TUserKey> : IRefreshTokenService<TUserKey>
{
    private readonly ConcurrentDictionary<string, RefreshToken<TUserKey>> tokens = new();
    private readonly ConcurrentDictionary<string, HashSet<string>> byUser = new();
    private readonly ConcurrentDictionary<Guid, HashSet<string>> byFamily = new();
    private readonly object gate = new();
    private readonly ILogger<InMemoryRefreshTokenService<TUserKey>> logger;
    private readonly TimeProvider time;
    private readonly RefreshTokensOptions settings;

    public InMemoryRefreshTokenService(ILogger<InMemoryRefreshTokenService<TUserKey>> logger)
        : this(logger, TimeProvider.System, Options.Create(new RefreshTokensOptions()))
    {
    }

    public InMemoryRefreshTokenService(
        ILogger<InMemoryRefreshTokenService<TUserKey>> logger,
        TimeProvider timeProvider,
        IOptions<RefreshTokensOptions> options)
    {
        this.logger = logger;
        time = timeProvider;
        settings = options.Value;
    }

    public Task StoreAsync(RefreshToken<TUserKey> refreshToken, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            tokens[refreshToken.Token] = refreshToken;
            Index(refreshToken);
        }

        return Task.CompletedTask;
    }

    public Task RevokeAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (tokens.TryGetValue(refreshToken, out var stored))
                stored.Revoked = DateTime.UtcNow;
        }

        return Task.CompletedTask;
    }

    public Task<RefreshToken<TUserKey>?> FindAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            return Task.FromResult(tokens.TryGetValue(refreshToken, out var stored) ? stored : null);
        }
    }

    public Task<RefreshToken<TUserKey>> RotateAsync(RefreshToken<TUserKey> oldToken, RefreshToken<TUserKey> newToken, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (!tokens.TryGetValue(oldToken.Token, out var stored))
                throw new InvalidOperationException("Refresh token not found.");

            if (!string.IsNullOrWhiteSpace(stored.DeviceId)
                && !string.Equals(stored.DeviceId, oldToken.DeviceId, StringComparison.Ordinal))
                throw new InvalidOperationException("Refresh token device mismatch.");

            var now = time.GetUtcNow().UtcDateTime;
            if (stored.Revoked is not null)
            {
                if (stored.ReplacedByToken is not null
                    && RefreshTokenReuse.IsWithinLeeway(stored.Revoked.Value, now, settings.ReuseLeewaySeconds)
                    && tokens.TryGetValue(stored.ReplacedByToken, out var child))
                    return Task.FromResult(child);

                RevokeFamily(stored);
                logger.LogWarning(
                    "Refresh token reuse detected for user {UserId}. Family {FamilyId} was revoked.",
                    stored.UserId,
                    stored.FamilyId);
                throw new InvalidOperationException("Refresh token reuse detected.");
            }

            var familyId = stored.FamilyId ?? newToken.FamilyId ?? Guid.NewGuid();
            stored.FamilyId = familyId;
            stored.Revoked = now;
            stored.ReplacedByToken = newToken.Token;
            stored.RevokedByIp = oldToken.RevokedByIp;
            newToken.FamilyId = familyId;
            newToken.DeviceId ??= stored.DeviceId;
            newToken.UserAgent ??= stored.UserAgent;
            tokens[newToken.Token] = newToken;
            Index(stored);
            Index(newToken);
            return Task.FromResult(newToken);
        }
    }

    public Task RevokeAllForUserAsync(TUserKey userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (!byUser.TryGetValue(UserIndex(userId), out var members))
                return Task.CompletedTask;

            foreach (var token in members.ToArray())
            {
                if (tokens.TryGetValue(token, out var stored))
                    stored.Revoked = DateTime.UtcNow;
            }
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<RefreshToken<TUserKey>>> ListActiveAsync(TUserKey userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (!byUser.TryGetValue(UserIndex(userId), out var members))
                return Task.FromResult<IReadOnlyList<RefreshToken<TUserKey>>>([]);

            IReadOnlyList<RefreshToken<TUserKey>> active = members
                .Select(token => tokens.TryGetValue(token, out var stored) ? stored : null)
                .Where(token => token is { IsActive: true })
                .Cast<RefreshToken<TUserKey>>()
                .ToArray();
            return Task.FromResult(active);
        }
    }

    private void Index(RefreshToken<TUserKey> token)
    {
        var userKey = UserIndex(token.UserId);
        if (!byUser.TryGetValue(userKey, out var userTokens))
        {
            userTokens = [];
            byUser[userKey] = userTokens;
        }

        userTokens.Add(token.Token);
        if (token.FamilyId is not Guid familyId)
            return;

        if (!byFamily.TryGetValue(familyId, out var familyTokens))
        {
            familyTokens = [];
            byFamily[familyId] = familyTokens;
        }

        familyTokens.Add(token.Token);
    }

    private void RevokeFamily(RefreshToken<TUserKey> stored)
    {
        if (stored.FamilyId is not Guid familyId || !byFamily.TryGetValue(familyId, out var members))
        {
            stored.Revoked ??= DateTime.UtcNow;
            return;
        }

        foreach (var token in members)
        {
            if (tokens.TryGetValue(token, out var member))
                member.Revoked ??= DateTime.UtcNow;
        }
    }

    private static string UserIndex(TUserKey userId) => userId?.ToString() ?? string.Empty;
}
