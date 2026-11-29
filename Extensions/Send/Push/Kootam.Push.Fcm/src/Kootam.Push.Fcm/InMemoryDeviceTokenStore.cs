using System.Collections.Concurrent;

namespace Kootam.Push.Fcm;

/// <summary>Process-local device tokens for samples and tests.</summary>
public sealed class InMemoryDeviceTokenStore : IDeviceTokenStore
{
    private readonly ConcurrentDictionary<string, string> byDevice = new();
    private readonly ConcurrentDictionary<string, string> deviceByToken = new();

    public Task RegisterAsync(string userId, string deviceId, string token, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var key = Key(userId, deviceId);
        if (byDevice.TryGetValue(key, out var previous))
            deviceByToken.TryRemove(previous, out _);

        byDevice[key] = token;
        deviceByToken[token] = key;
        return Task.CompletedTask;
    }

    public Task UnregisterAsync(string userId, string deviceId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var key = Key(userId, deviceId);
        if (byDevice.TryRemove(key, out var token))
            deviceByToken.TryRemove(token, out _);

        return Task.CompletedTask;
    }

    public Task RemoveTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (deviceByToken.TryRemove(token, out var key))
            byDevice.TryRemove(key, out _);

        return Task.CompletedTask;
    }

    public Task<string?> GetAsync(string userId, string deviceId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(byDevice.TryGetValue(Key(userId, deviceId), out var token) ? token : null);
    }

    private static string Key(string userId, string deviceId) => userId + "\n" + deviceId;
}
