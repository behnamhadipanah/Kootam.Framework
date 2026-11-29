using System.Text.Json;
using Kootam.Caching.Abstractions;
using StackExchange.Redis;

namespace Kootam.Caching.Redis.Adapter;

public partial class RedisCacheAdapter : IAtomicCounter, IDistributedLock, ICacheGetAndRemove
{
    private static readonly JsonSerializerOptions CacheJson = new()
    {
        PropertyNameCaseInsensitive = true
    };

    /// <inheritdoc />
    public async Task<CounterResult> IncrementAsync(string key, TimeSpan ttlOnCreate, long by = 1, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var db = _redisContext.GetDatabase(_configName);
        var ttlMs = Math.Max(1, (long)ttlOnCreate.TotalMilliseconds);
        var raw = await db.ScriptEvaluateAsync(
            RedisAtomicScripts.Increment,
            new RedisKey[] { RedisKeys.Literal(key) },
            new RedisValue[] { by, ttlMs });

        var values = (RedisResult[])raw!;
        var value = (long)values[0];
        var pttl = (long)values[1];
        TimeSpan? remaining = pttl >= 0 ? TimeSpan.FromMilliseconds(pttl) : null;
        return new CounterResult(value, remaining);
    }

    /// <inheritdoc />
    async Task<long> IAtomicCounter.GetAsync(string key, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var db = _redisContext.GetDatabase(_configName);
        var raw = await db.StringGetAsync(RedisKeys.Literal(key));
        return raw.HasValue && long.TryParse(raw.ToString(), out var value) ? value : 0;
    }

    /// <inheritdoc />
    public async Task ResetAsync(string key, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var db = _redisContext.GetDatabase(_configName);
        await db.KeyDeleteAsync(RedisKeys.Literal(key));
    }

    /// <inheritdoc />
    public async Task<T?> GetAndRemoveAsync<T>(string key) where T : class
    {
        var db = _redisContext.GetDatabase(_configName);
        var raw = await db.ScriptEvaluateAsync(
            RedisAtomicScripts.GetAndDelete,
            new RedisKey[] { RedisKeys.Literal(key) });
        if (raw.IsNull)
            return null;

        var json = raw.ToString();
        if (string.IsNullOrWhiteSpace(json))
            return null;

        return JsonSerializer.Deserialize<T>(json, CacheJson);
    }

    /// <inheritdoc />
    public async Task<ILockHandle?> TryAcquireAsync(string key, TimeSpan ttl, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var db = _redisContext.GetDatabase(_configName);
        var token = Guid.NewGuid().ToString("N");
        var literalKey = RedisKeys.Literal(key);
        var acquired = await db.StringSetAsync(literalKey, token, ttl, When.NotExists);
        return acquired ? new RedisLockHandle(db, literalKey, token) : null;
    }

    private sealed class RedisLockHandle(IDatabase database, string key, string token) : ILockHandle
    {
        private int released;

        public string Key { get; } = key;

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref released, 1) == 1)
                return;

            await database.ScriptEvaluateAsync(
                RedisAtomicScripts.CompareAndDelete,
                new RedisKey[] { Key },
                new RedisValue[] { token });
        }
    }
}
