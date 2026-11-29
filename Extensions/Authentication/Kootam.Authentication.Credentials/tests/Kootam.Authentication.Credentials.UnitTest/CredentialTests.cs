using Kootam.Authentication.Abstractions.Models;
using Kootam.Authentication.Abstractions.Services;
using Kootam.Authentication.Credentials;
using Kootam.Caching.InMemory.Adapter;
using Microsoft.Extensions.Options;
using Xunit;

namespace Kootam.Authentication.Credentials.UnitTest;

public class CredentialTests
{
    [Fact]
    public void Password_login_requires_otp_history_and_a_trusted_device()
    {
        var cache = new InMemoryCacheAdapter();
        var devices = new CacheTrustedDeviceStore(cache);
        var policy = new DefaultLoginPolicy(devices);
        var never = new LoginContext("user", "device", false, false, false);
        var unknown = new LoginContext("user", "device", true, false, false);

        Assert.Equal(LoginRequirement.Otp, policy.Evaluate(never));
        Assert.Equal(LoginRequirement.Otp, policy.Evaluate(unknown));

        devices.TrustAsync("user", "device", "agent").GetAwaiter().GetResult();
        Assert.Equal(LoginRequirement.PasswordAllowed, policy.Evaluate(unknown));
        Assert.Equal(LoginRequirement.Otp, policy.Evaluate(unknown with { PasswordRecentlyReset = true }));
        Assert.Equal(LoginRequirement.Otp, policy.Evaluate(unknown with { PhoneRecentlyChanged = true }));
    }

    [Fact]
    public async Task Set_password_requires_a_fresh_otp_grant_and_lockout_blocks_verify()
    {
        var cache = new InMemoryCacheAdapter();
        var hashes = new MemoryHashStore();
        var grants = new CacheOtpGrantStore(cache, Options.Create(new CredentialOptions()));
        var service = new PasswordCredentialService(
            hashes,
            new PlainHasher(),
            grants,
            cache,
            Options.Create(new CredentialOptions { MaxFailedAttempts = 5, LockoutMinutes = 15, MinLength = 8 }));

        var missing = await service.SetPasswordAsync("user", "long-password");
        Assert.False(missing.Succeeded);

        await grants.GrantAsync("user");
        var set = await service.SetPasswordAsync("user", "long-password");
        Assert.True(set.Succeeded);
        Assert.Equal(PasswordVerifyStatus.Success, (await service.VerifyAsync("user", "long-password")).Status);

        for (var attempt = 0; attempt < 4; attempt++)
            Assert.Equal(PasswordVerifyStatus.Failed, (await service.VerifyAsync("user", "wrong-password")).Status);

        Assert.Equal(PasswordVerifyStatus.Locked, (await service.VerifyAsync("user", "wrong-password")).Status);
        Assert.Equal(PasswordVerifyStatus.Locked, (await service.VerifyAsync("user", "long-password")).Status);
    }

    private sealed class PlainHasher : IPasswordHasherService
    {
        public string HashPassword(string password) => "hash:" + password;

        public bool VerifyPassword(string password, string hashedPassword) => hashedPassword == "hash:" + password;
    }

    private sealed class MemoryHashStore : IPasswordHashStore
    {
        private readonly Dictionary<string, string> hashes = [];

        public Task<string?> GetHashAsync(string userId, CancellationToken cancellationToken = default)
            => Task.FromResult(hashes.TryGetValue(userId, out var hash) ? hash : null);

        public Task SetHashAsync(string userId, string passwordHash, CancellationToken cancellationToken = default)
        {
            hashes[userId] = passwordHash;
            return Task.CompletedTask;
        }
    }
}
