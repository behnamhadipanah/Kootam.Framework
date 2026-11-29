using Kootam.Authentication.Abstractions.Models;
using Kootam.Authentication.Abstractions.Services;
using Kootam.Caching.Abstractions;
using Microsoft.Extensions.Options;

namespace Kootam.Authentication.Credentials;

/// <summary>Password set, change, and verify against <see cref="IPasswordHashStore"/>.</summary>
public sealed class PasswordCredentialService(
    IPasswordHashStore hashes,
    IPasswordHasherService hasher,
    IOtpGrantStore grants,
    IAtomicCounter counters,
    IOptions<CredentialOptions> options) : IPasswordCredentialService
{
    public async Task<CredentialResult> SetPasswordAsync(string userId, string password, CancellationToken cancellationToken = default)
    {
        var lengthError = ValidateLength(password);
        if (lengthError is not null)
            return lengthError;

        if (!await grants.ConsumeAsync(userId, cancellationToken))
            return CredentialResult.Fail("A verified OTP is required before setting a password.");

        await hashes.SetHashAsync(userId, hasher.HashPassword(password), cancellationToken);
        return CredentialResult.Success();
    }

    public async Task<CredentialResult> ChangePasswordAsync(
        string userId,
        string oldPassword,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        var lengthError = ValidateLength(newPassword);
        if (lengthError is not null)
            return lengthError;

        var current = await VerifyAsync(userId, oldPassword, cancellationToken);
        if (!current.Succeeded)
            return CredentialResult.Fail(current.Status == PasswordVerifyStatus.Locked
                ? "The account is locked."
                : "The current password is wrong.");

        await hashes.SetHashAsync(userId, hasher.HashPassword(newPassword), cancellationToken);
        return CredentialResult.Success();
    }

    public async Task<PasswordVerifyResult> VerifyAsync(string userId, string password, CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        var key = FailureKey(userId);
        var max = Math.Max(1, settings.MaxFailedAttempts);
        if (await counters.GetAsync(key, cancellationToken) >= max)
            return new PasswordVerifyResult(PasswordVerifyStatus.Locked);

        var hash = await hashes.GetHashAsync(userId, cancellationToken);
        if (hash is null || !hasher.VerifyPassword(password, hash))
        {
            var count = await counters.IncrementAsync(
                key,
                TimeSpan.FromMinutes(Math.Max(1, settings.LockoutMinutes)),
                ct: cancellationToken);
            return new PasswordVerifyResult(count.Value >= max
                ? PasswordVerifyStatus.Locked
                : PasswordVerifyStatus.Failed);
        }

        await counters.ResetAsync(key, cancellationToken);
        return new PasswordVerifyResult(PasswordVerifyStatus.Success);
    }

    private CredentialResult? ValidateLength(string password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < Math.Max(1, options.Value.MinLength))
            return CredentialResult.Fail($"Password must be at least {options.Value.MinLength} characters.");

        return null;
    }

    private static string FailureKey(string userId) => $"auth:password-failures:{userId}";
}
