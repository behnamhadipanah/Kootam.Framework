namespace Kootam.Authentication.Redis.Services;

/// <summary>
/// Compare-and-set rotation. The write commits only when the stored JSON is still the expected value,
/// so two presentations of the same token cannot both create a child.
/// </summary>
public static class RefreshRotationScript
{
    public const string CompareAndSet = """
        local current = redis.call('GET', KEYS[1])
        if not current then
          return { 'missing' }
        end
        if current ~= ARGV[1] then
          return { 'changed' }
        end

        local function set_with_ttl(key, value, ttl)
          ttl = tonumber(ttl)
          if ttl > 0 then
            redis.call('SET', key, value, 'PX', ttl)
          else
            redis.call('SET', key, value)
          end
        end

        set_with_ttl(KEYS[1], ARGV[2], ARGV[6])
        set_with_ttl(KEYS[2], ARGV[3], ARGV[7])
        set_with_ttl(KEYS[3], ARGV[4], ARGV[8])
        redis.call('SADD', KEYS[4], ARGV[9])
        redis.call('SADD', KEYS[5], ARGV[9])
        redis.call('SADD', KEYS[4], ARGV[5])
        redis.call('SADD', KEYS[5], ARGV[5])
        return { 'rotated' }
        """;
}
