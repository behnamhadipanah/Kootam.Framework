using Kootam.Authentication.Abstractions.Services;
using Kootam.Caching.Abstractions;
using Microsoft.Extensions.Options;

namespace Kootam.Authentication.Credentials;

/// <summary>Short-lived OTP grant stored in <see cref="ICacheStore"/>.</summary>
public sealed class CacheOtpGrantStore(ICacheStore cache, IOptions<CredentialOptions> options) : IOtpGrantStore
{
    public Task GrantAsync(string userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var ttl = TimeSpan.FromMinutes(Math.Max(1, options.Value.OtpGrantMinutes));
        return cache.SetAsync(Key(userId), new OtpGrantMarker(), ttl);
    }

    public async Task<bool> ConsumeAsync(string userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var marker = await cache.GetAsync<OtpGrantMarker>(Key(userId));
        if (marker is null)
            return false;

        await cache.RemoveAsync(Key(userId));
        return true;
    }

    private static string Key(string userId) => $"auth:otp-grant:{userId}";

    /// <summary>Presence-only cache value.</summary>
    public sealed class OtpGrantMarker;
}
