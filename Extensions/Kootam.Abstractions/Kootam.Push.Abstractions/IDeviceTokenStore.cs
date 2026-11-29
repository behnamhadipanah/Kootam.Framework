namespace Kootam.Push;

/// <summary>Registers and removes device tokens for a user.</summary>
public interface IDeviceTokenStore
{
    Task RegisterAsync(string userId, string deviceId, string token, CancellationToken cancellationToken = default);

    Task UnregisterAsync(string userId, string deviceId, CancellationToken cancellationToken = default);

    /// <summary>Removes whichever device currently holds <paramref name="token"/>.</summary>
    Task RemoveTokenAsync(string token, CancellationToken cancellationToken = default);

    Task<string?> GetAsync(string userId, string deviceId, CancellationToken cancellationToken = default);
}
