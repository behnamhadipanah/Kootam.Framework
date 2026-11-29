namespace Kootam.Authentication.Abstractions.Services;

/// <summary>Remembers devices that completed OTP for a user.</summary>
public interface ITrustedDeviceStore
{
    Task TrustAsync(string userId, string deviceId, string? userAgent, CancellationToken cancellationToken = default);

    Task<bool> IsTrustedAsync(string userId, string deviceId, CancellationToken cancellationToken = default);

    Task RevokeAsync(string userId, string deviceId, CancellationToken cancellationToken = default);

    Task RevokeAllAsync(string userId, CancellationToken cancellationToken = default);
}
