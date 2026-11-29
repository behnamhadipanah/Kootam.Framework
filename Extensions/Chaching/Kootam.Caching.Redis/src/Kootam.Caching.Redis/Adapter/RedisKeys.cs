namespace Kootam.Caching.Redis.Adapter;

/// <summary>
/// Cache entries, atomic counters, and locks share one key space.
/// Keys are stored exactly as supplied. There is no configured prefix.
/// Values such as <c>auth:*</c> are literal on every path.
/// </summary>
public static class RedisKeys
{
    /// <summary>Returns <paramref name="key"/> unchanged.</summary>
    public static string Literal(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return key;
    }
}
