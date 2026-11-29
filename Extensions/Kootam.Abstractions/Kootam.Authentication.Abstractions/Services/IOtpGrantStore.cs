namespace Kootam.Authentication.Abstractions.Services;

/// <summary>One-time proof that the user completed OTP verification in this session.</summary>
public interface IOtpGrantStore
{
    Task GrantAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>Returns true once, then the grant is gone.</summary>
    Task<bool> ConsumeAsync(string userId, CancellationToken cancellationToken = default);
}
