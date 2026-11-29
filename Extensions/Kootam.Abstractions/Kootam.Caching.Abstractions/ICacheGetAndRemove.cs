namespace Kootam.Caching.Abstractions;

/// <summary>
/// Reads and deletes one cache entry in a single step.
/// Keys are literal. Cache, counters, and locks do not add a prefix.
/// </summary>
public interface ICacheGetAndRemove
{
    /// <summary>Returns the current value and deletes it. A missing or expired key returns null.</summary>
    Task<T?> GetAndRemoveAsync<T>(string key) where T : class;
}
