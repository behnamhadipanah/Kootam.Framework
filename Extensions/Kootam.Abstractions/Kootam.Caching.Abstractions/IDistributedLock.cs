namespace Kootam.Caching.Abstractions;

/// <summary>
/// Handle for a lock acquired by <see cref="IDistributedLock"/>. Disposing releases the lock only when the token still matches.
/// </summary>
public interface ILockHandle : IAsyncDisposable
{
    /// <summary>Lock key.</summary>
    string Key { get; }
}

/// <summary>
/// Single-holder lock. Acquire is <c>SET key token NX PX ttl</c>. Release is compare-and-delete.
/// Keys are literal and share the <see cref="ICacheStore"/> key space. No prefix is added.
/// </summary>
public interface IDistributedLock
{
    /// <summary>
    /// Tries to acquire <paramref name="key"/> for <paramref name="ttl"/>. Returns null when another holder already owns it.
    /// </summary>
    Task<ILockHandle?> TryAcquireAsync(string key, TimeSpan ttl, CancellationToken ct = default);
}
