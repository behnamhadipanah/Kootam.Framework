using Kootam.Caching.Abstractions;
using Kootam.Caching.InMemory.Adapter;
using Kootam.Caching.InMemory.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Kootam.Caching.InMemory.UnitTest;

public class InMemoryCacheAdapterTests
{
    [Fact]
    public async Task Expired_entry_is_absent_on_the_next_read()
    {
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 11, 4, 8, 0, 0, TimeSpan.Zero));
        var cache = new InMemoryCacheAdapter(clock);
        await cache.SetAsync("code", new Payload("123456"), TimeSpan.FromMinutes(10));

        clock.Move(TimeSpan.FromMinutes(11));

        Assert.Null(await cache.GetAsync<Payload>("code"));
        Assert.False(await cache.ExistsAsync("code"));
    }

    [Fact]
    public async Task Entry_without_expiry_remains()
    {
        var cache = new InMemoryCacheAdapter();
        await cache.SetAsync("code", new Payload("123456"));

        var stored = await cache.GetAsync<Payload>("code");

        Assert.NotNull(stored);
        Assert.Equal("123456", stored.Value);
        Assert.True(await cache.RemoveAsync("code"));
        Assert.Null(await cache.GetAsync<Payload>("code"));
    }

    [Fact]
    public void AddInMemoryCaching_resolves_the_store()
    {
        var services = new ServiceCollection();
        services.AddInMemoryCaching();

        using var provider = services.BuildServiceProvider();

        var store = provider.GetRequiredService<ICacheStore>();
        Assert.IsType<InMemoryCacheAdapter>(store);
        Assert.Same(store, provider.GetRequiredService<IAtomicCounter>());
        Assert.Same(store, provider.GetRequiredService<IDistributedLock>());
        Assert.Same(store, provider.GetRequiredService<ICacheGetAndRemove>());
    }

    [Fact]
    public async Task Cache_counter_and_lock_keys_are_stored_literally()
    {
        var cache = new InMemoryCacheAdapter();
        await cache.SetAsync("auth:literal", new Payload("v"));

        Assert.NotNull(await cache.GetAsync<Payload>("auth:literal"));
        Assert.Null(await cache.GetAsync<Payload>("prefix:auth:literal"));

        var taken = await cache.GetAndRemoveAsync<Payload>("auth:literal");
        Assert.Equal("v", taken?.Value);
        Assert.Null(await cache.GetAsync<Payload>("auth:literal"));

        var counter = await cache.IncrementAsync("auth:literal-count", TimeSpan.FromMinutes(1));
        Assert.Equal(1, counter.Value);
        Assert.Equal(1, await ((IAtomicCounter)cache).GetAsync("auth:literal-count"));

        var handle = await cache.TryAcquireAsync("auth:literal-lock", TimeSpan.FromSeconds(5));
        Assert.NotNull(handle);
        Assert.Equal("auth:literal-lock", handle.Key);
    }

    private sealed record Payload(string Value);

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        private DateTimeOffset utcNow = utcNow;

        public void Move(TimeSpan by) => utcNow = utcNow.Add(by);

        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
