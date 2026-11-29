namespace Kootam.Caching.Abstractions;

/// <summary>
/// Atomic integer counter. The time to live is applied only when the key is created.
/// </summary>
public interface IAtomicCounter
{
    /// <summary>
    /// Increments the key by <paramref name="by"/>. Creates the key with <paramref name="ttlOnCreate"/> when it is absent.
    /// Later increments do not extend that time to live.
    /// </summary>
    Task<CounterResult> IncrementAsync(string key, TimeSpan ttlOnCreate, long by = 1, CancellationToken ct = default);

    /// <summary>Returns the current value, or zero when the key is absent.</summary>
    Task<long> GetAsync(string key, CancellationToken ct = default);

    /// <summary>Deletes the counter key.</summary>
    Task ResetAsync(string key, CancellationToken ct = default);
}
