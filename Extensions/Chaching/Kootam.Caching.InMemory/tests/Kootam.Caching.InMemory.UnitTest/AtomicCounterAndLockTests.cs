using Kootam.Caching.InMemory.Adapter;
using Xunit;

namespace Kootam.Caching.InMemory.UnitTest;

public class AtomicCounterAndLockTests
{
    [Fact]
    public async Task Parallel_increments_reach_the_exact_total()
    {
        var cache = new InMemoryCacheAdapter();
        await Task.WhenAll(Enumerable.Range(0, 100).Select(_ =>
            cache.IncrementAsync("hits", TimeSpan.FromMinutes(5))));

        Assert.Equal(100, await cache.GetAsync("hits"));
    }

    [Fact]
    public async Task Ttl_is_set_once_and_not_extended()
    {
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 11, 4, 8, 0, 0, TimeSpan.Zero));
        var cache = new InMemoryCacheAdapter(clock);

        var created = await cache.IncrementAsync("hits", TimeSpan.FromMinutes(10));
        Assert.Equal(1, created.Value);
        Assert.Equal(TimeSpan.FromMinutes(10), created.RemainingTtl);

        clock.Move(TimeSpan.FromMinutes(6));
        var again = await cache.IncrementAsync("hits", TimeSpan.FromMinutes(10));

        Assert.Equal(2, again.Value);
        Assert.NotNull(again.RemainingTtl);
        Assert.True(again.RemainingTtl < TimeSpan.FromMinutes(5));

        clock.Move(TimeSpan.FromMinutes(5));
        Assert.Equal(0, await cache.GetAsync("hits"));
    }

    [Fact]
    public async Task Lock_is_exclusive_until_it_expires_and_wrong_token_is_a_no_op()
    {
        var clock = new FixedTimeProvider(new DateTimeOffset(2026, 11, 4, 8, 0, 0, TimeSpan.Zero));
        var cache = new InMemoryCacheAdapter(clock);

        var first = await cache.TryAcquireAsync("job", TimeSpan.FromMinutes(1));
        Assert.NotNull(first);
        Assert.Equal("job", first.Key);
        Assert.Null(await cache.TryAcquireAsync("job", TimeSpan.FromMinutes(1)));
        Assert.False(cache.Release("job", "wrong-token"));
        Assert.Null(await cache.TryAcquireAsync("job", TimeSpan.FromMinutes(1)));

        clock.Move(TimeSpan.FromMinutes(2));
        var second = await cache.TryAcquireAsync("job", TimeSpan.FromMinutes(1));
        Assert.NotNull(second);

        await first.DisposeAsync();
        Assert.Null(await cache.TryAcquireAsync("job", TimeSpan.FromMinutes(1)));

        await second.DisposeAsync();
        Assert.NotNull(await cache.TryAcquireAsync("job", TimeSpan.FromMinutes(1)));
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        private DateTimeOffset utcNow = utcNow;

        public void Move(TimeSpan by) => utcNow = utcNow.Add(by);

        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
