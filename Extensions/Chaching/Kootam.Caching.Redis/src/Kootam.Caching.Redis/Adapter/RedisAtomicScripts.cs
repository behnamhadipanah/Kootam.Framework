namespace Kootam.Caching.Redis.Adapter;

/// <summary>
/// Lua scripts for atomic counters, locks, and get-and-delete.
/// Keys are passed through <see cref="RedisKeys.Literal"/> with no prefix.
/// </summary>
public static class RedisAtomicScripts
{
    /// <summary>
    /// INCRBY, then PEXPIRE only when the new value equals the increment (the key was just created).
    /// Returns { value, pttl }.
    /// </summary>
    public const string Increment = """
        local by = tonumber(ARGV[1])
        local ttl = tonumber(ARGV[2])
        local value = redis.call('INCRBY', KEYS[1], by)
        if value == by then
          redis.call('PEXPIRE', KEYS[1], ttl)
        end
        local pttl = redis.call('PTTL', KEYS[1])
        return { value, pttl }
        """;

    /// <summary>Deletes the key only when its current value equals the token.</summary>
    public const string CompareAndDelete = """
        if redis.call('GET', KEYS[1]) == ARGV[1] then
          return redis.call('DEL', KEYS[1])
        end
        return 0
        """;

    /// <summary>Returns the current string value and deletes the key. A missing key returns nil.</summary>
    public const string GetAndDelete = """
        local value = redis.call('GET', KEYS[1])
        if value then
          redis.call('DEL', KEYS[1])
        end
        return value
        """;
}
