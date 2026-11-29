using Kootam.Authentication.Abstractions.Models;
using Kootam.Authentication.Abstractions.Services;
using Kootam.Authentication.Credentials;
using Kootam.Caching.InMemory.Adapter;
using Microsoft.Extensions.Options;

var cache = new InMemoryCacheAdapter();
var grants = new CacheOtpGrantStore(cache, Options.Create(new CredentialOptions()));
var devices = new CacheTrustedDeviceStore(cache);
var policy = new DefaultLoginPolicy(devices);
await grants.GrantAsync("user-1");
var passwords = new PasswordCredentialService(new MemoryHashStore(), new PlainHasher(), grants, cache, Options.Create(new CredentialOptions()));
var set = await passwords.SetPasswordAsync("user-1", "long-password");
await devices.TrustAsync("user-1", "device-1", "sample");
var requirement = policy.Evaluate(new LoginContext("user-1", "device-1", true, false, false));
Console.WriteLine($"Password set: {set.Succeeded}. Login requirement: {requirement}.");

internal sealed class PlainHasher : IPasswordHasherService
{
    public string HashPassword(string password) => "hash:" + password;
    public bool VerifyPassword(string password, string hashedPassword) => hashedPassword == "hash:" + password;
}

internal sealed class MemoryHashStore : IPasswordHashStore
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
