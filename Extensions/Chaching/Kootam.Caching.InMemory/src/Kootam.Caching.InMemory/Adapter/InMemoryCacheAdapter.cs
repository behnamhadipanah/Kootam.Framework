using System.Collections.Concurrent;
using Kootam.Caching.Abstractions;

namespace Kootam.Caching.InMemory.Adapter;

public class InMemoryCacheAdapter : ICacheStore, IAtomicCounter, IDistributedLock, ICacheGetAndRemove
{
    private readonly ConcurrentDictionary<string, Entry> store = new();
    private readonly ConcurrentDictionary<string, CounterEntry> counters = new();
    private readonly ConcurrentDictionary<string, LockEntry> locks = new();
    private readonly object gate = new();
    private readonly TimeProvider clock;

    public InMemoryCacheAdapter(TimeProvider? timeProvider = null)
    {
        clock = timeProvider ?? TimeProvider.System;
    }

    public Task<T?> GetAsync<T>(string key) where T : class
        => Task.FromResult(Read(key) as T);

    public Task<bool> ExistsAsync(string key)
        => Task.FromResult(Read(key) is not null);

    public Task SetAsync<T>(string key, T value, TimeSpan? expiry = null) where T : class
    {
        DateTimeOffset? expiresAt = expiry is null ? null : clock.GetUtcNow().Add(expiry.Value);
        store[key] = new Entry(value, expiresAt);
        return Task.CompletedTask;
    }

    public Task<bool> RemoveAsync(string key)
        => Task.FromResult(store.TryRemove(key, out _));

    public Task<T?> GetAndRemoveAsync<T>(string key) where T : class
    {
        lock (gate)
        {
            var value = Read(key) as T;
            if (value is not null)
                store.TryRemove(key, out _);

            return Task.FromResult(value);
        }
    }

    private object? Read(string key)
    {
        if (!store.TryGetValue(key, out var entry))
            return null;

        if (entry.ExpiresAt is { } expiresAt && expiresAt <= clock.GetUtcNow())
        {
            store.TryRemove(new KeyValuePair<string, Entry>(key, entry));
            return null;
        }

        return entry.Value;
    }

    public Task<CounterResult> IncrementAsync(string key, TimeSpan ttlOnCreate, long by = 1, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        lock (gate)
        {
            var now = clock.GetUtcNow();
            if (!counters.TryGetValue(key, out var current) || IsExpired(current.ExpiresAt, now))
            {
                var created = new CounterEntry(by, now.Add(ttlOnCreate));
                counters[key] = created;
                return Task.FromResult(new CounterResult(created.Value, ttlOnCreate));
            }

            var value = current.Value + by;
            var expiresAt = value == by ? now.Add(ttlOnCreate) : current.ExpiresAt;
            counters[key] = current with { Value = value, ExpiresAt = expiresAt };
            return Task.FromResult(new CounterResult(value, Remaining(expiresAt, now)));
        }
    }

    public Task<long> GetAsync(string key, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        lock (gate)
        {
            var now = clock.GetUtcNow();
            if (!counters.TryGetValue(key, out var current) || IsExpired(current.ExpiresAt, now))
            {
                counters.TryRemove(key, out _);
                return Task.FromResult(0L);
            }

            return Task.FromResult(current.Value);
        }
    }

    public Task ResetAsync(string key, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        counters.TryRemove(key, out _);
        return Task.CompletedTask;
    }

    public Task<ILockHandle?> TryAcquireAsync(string key, TimeSpan ttl, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        lock (gate)
        {
            var now = clock.GetUtcNow();
            if (locks.TryGetValue(key, out var current) && !IsExpired(current.ExpiresAt, now))
                return Task.FromResult<ILockHandle?>(null);

            var token = Guid.NewGuid().ToString("N");
            locks[key] = new LockEntry(token, now.Add(ttl));
            return Task.FromResult<ILockHandle?>(new MemoryLockHandle(this, key, token));
        }
    }

    internal bool Release(string key, string token)
    {
        lock (gate)
        {
            if (!locks.TryGetValue(key, out var current) || !string.Equals(current.Token, token, StringComparison.Ordinal))
                return false;

            locks.TryRemove(key, out _);
            return true;
        }
    }

    private static bool IsExpired(DateTimeOffset? expiresAt, DateTimeOffset now)
        => expiresAt is { } deadline && deadline <= now;

    private static TimeSpan? Remaining(DateTimeOffset? expiresAt, DateTimeOffset now)
        => expiresAt is { } deadline && deadline > now ? deadline - now : null;

    private sealed record Entry(object Value, DateTimeOffset? ExpiresAt);

    private sealed record CounterEntry(long Value, DateTimeOffset? ExpiresAt);

    private sealed record LockEntry(string Token, DateTimeOffset ExpiresAt);

    private sealed class MemoryLockHandle(InMemoryCacheAdapter owner, string key, string token) : ILockHandle
    {
        private int released;

        public string Key { get; } = key;

        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref released, 1) == 0)
                owner.Release(Key, token);

            return ValueTask.CompletedTask;
        }
    }
}
