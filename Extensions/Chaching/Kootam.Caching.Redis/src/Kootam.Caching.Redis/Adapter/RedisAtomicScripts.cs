namespace Kootam.Caching.Redis.Adapter;

/// <summary>
/// Lua scripts for atomic counters and locks. Keys are passed through unchanged.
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
}
