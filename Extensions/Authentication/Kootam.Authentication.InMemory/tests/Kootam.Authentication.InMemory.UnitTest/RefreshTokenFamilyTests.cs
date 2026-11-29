using Kootam.Authentication.Abstractions.Models;
using Kootam.Authentication.Abstractions.Options;
using Kootam.Authentication.InMemory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Kootam.Authentication.InMemory.UnitTest;

public class RefreshTokenFamilyTests
{
    [Fact]
    public async Task Reuse_of_a_rotated_token_revokes_the_family()
    {
        var clock = new MutableTime(DateTimeOffset.UtcNow);
        var store = Create(clock, 30);
        var family = Guid.NewGuid();
        var original = Token("original", family, "phone");
        await store.StoreAsync(original);
        var rotated = Token("rotated", family, "phone");
        await store.RotateAsync(Presented(original), rotated);

        clock.Advance(TimeSpan.FromSeconds(31));
        var replay = Presented(original);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.RotateAsync(replay, Token("attacker", family, "phone")));

        Assert.Empty(await store.ListActiveAsync(7));
    }

    [Fact]
    public async Task Repeat_inside_the_leeway_returns_the_same_child()
    {
        var clock = new MutableTime(DateTimeOffset.UtcNow);
        var store = Create(clock, 30);
        var family = Guid.NewGuid();
        var original = Token("original", family, "phone");
        await store.StoreAsync(original);
        var rotated = Token("rotated", family, "phone");

        var first = await store.RotateAsync(Presented(original), rotated);
        var replay = await store.RotateAsync(Presented(original), Token("second", family, "phone"));

        Assert.Equal(rotated.Token, first.Token);
        Assert.Equal(rotated.Token, replay.Token);
        var active = await store.ListActiveAsync(7);
        Assert.Single(active);
        Assert.Equal(rotated.Token, active[0].Token);
    }

    [Fact]
    public async Task Concurrent_rotations_keep_one_child()
    {
        var store = Create(new MutableTime(DateTimeOffset.UtcNow), 30);
        var family = Guid.NewGuid();
        var original = Token("original", family, "phone");
        await store.StoreAsync(original);

        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(index =>
            store.RotateAsync(Presented(original), Token("child-" + index, family, "phone"))));

        var active = await store.ListActiveAsync(7);
        Assert.Single(active);
        Assert.All(results, result => Assert.Equal(active[0].Token, result.Token));
    }

    [Fact]
    public async Task Logout_all_revokes_every_active_token()
    {
        var store = new InMemoryRefreshTokenService<long>(NullLogger<InMemoryRefreshTokenService<long>>.Instance);
        await store.StoreAsync(Token("one", Guid.NewGuid(), "phone"));
        await store.StoreAsync(Token("two", Guid.NewGuid(), "laptop"));

        await store.RevokeAllForUserAsync(7);

        Assert.Empty(await store.ListActiveAsync(7));
    }

    [Fact]
    public async Task Device_mismatch_is_rejected()
    {
        var store = new InMemoryRefreshTokenService<long>(NullLogger<InMemoryRefreshTokenService<long>>.Instance);
        var original = Token("original", Guid.NewGuid(), "phone");
        await store.StoreAsync(original);
        var presented = Presented(original);
        presented.DeviceId = "laptop";

        await Assert.ThrowsAsync<InvalidOperationException>(() => store.RotateAsync(presented, Token("next", original.FamilyId, "laptop")));
        Assert.Single(await store.ListActiveAsync(7));
    }

    private static InMemoryRefreshTokenService<long> Create(TimeProvider clock, int leewaySeconds)
        => new(
            NullLogger<InMemoryRefreshTokenService<long>>.Instance,
            clock,
            Options.Create(new RefreshTokensOptions { ReuseLeewaySeconds = leewaySeconds }));

    private static RefreshToken<long> Token(string value, Guid? family, string device)
        => new()
        {
            Id = Guid.NewGuid(),
            UserId = 7,
            Token = value,
            Created = DateTime.UtcNow,
            CreatedByIp = "127.0.0.1",
            Expires = DateTime.UtcNow.AddDays(7),
            DeviceId = device,
            FamilyId = family,
            UserAgent = "test"
        };

    private static RefreshToken<long> Presented(RefreshToken<long> stored)
        => new()
        {
            UserId = stored.UserId,
            Token = stored.Token,
            CreatedByIp = stored.CreatedByIp,
            DeviceId = stored.DeviceId,
            FamilyId = stored.FamilyId,
            UserAgent = stored.UserAgent
        };

    private sealed class MutableTime(DateTimeOffset utcNow) : TimeProvider
    {
        private DateTimeOffset utcNow = utcNow;

        public void Advance(TimeSpan by) => utcNow = utcNow.Add(by);

        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
