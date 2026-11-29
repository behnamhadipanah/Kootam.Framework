using Kootam.Authentication.Abstractions.Services;
using Kootam.Caching.Abstractions;

namespace Kootam.Authentication.Credentials;

/// <summary>Stores trusted devices in <see cref="ICacheStore"/>, one key per user.</summary>
public sealed class CacheTrustedDeviceStore(ICacheStore cache) : ITrustedDeviceStore
{
    public async Task TrustAsync(string userId, string deviceId, string? userAgent, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var set = await cache.GetAsync<TrustedDeviceSet>(Key(userId)) ?? new TrustedDeviceSet();
        set.Devices.RemoveAll(device => device.DeviceId == deviceId);
        set.Devices.Add(new TrustedDeviceRecord { DeviceId = deviceId, UserAgent = userAgent });
        await cache.SetAsync(Key(userId), set);
    }

    public async Task<bool> IsTrustedAsync(string userId, string deviceId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var set = await cache.GetAsync<TrustedDeviceSet>(Key(userId));
        return set?.Devices.Any(device => device.DeviceId == deviceId) == true;
    }

    public async Task RevokeAsync(string userId, string deviceId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var set = await cache.GetAsync<TrustedDeviceSet>(Key(userId));
        if (set is null)
            return;

        set.Devices.RemoveAll(device => device.DeviceId == deviceId);
        await cache.SetAsync(Key(userId), set);
    }

    public Task RevokeAllAsync(string userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return cache.RemoveAsync(Key(userId));
    }

    private static string Key(string userId) => $"auth:trusted-devices:{userId}";
}

/// <summary>Cache payload for one user's trusted devices.</summary>
public sealed class TrustedDeviceSet
{
    public List<TrustedDeviceRecord> Devices { get; set; } = [];
}

/// <summary>One trusted device.</summary>
public sealed class TrustedDeviceRecord
{
    public string DeviceId { get; set; } = string.Empty;

    public string? UserAgent { get; set; }
}
