namespace Kootam.Authentication.Abstractions.Services;

/// <summary>Application-owned storage for a user's password hash.</summary>
public interface IPasswordHashStore
{
    Task<string?> GetHashAsync(string userId, CancellationToken cancellationToken = default);

    Task SetHashAsync(string userId, string passwordHash, CancellationToken cancellationToken = default);
}
