using Kootam.Authentication.Abstractions.Models;
using Kootam.Authentication.InMemory;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Kootam.Authentication.InMemory.UnitTest;

public class RefreshTokenFamilyTests
{
    [Fact]
    public async Task Reuse_of_a_rotated_token_revokes_the_family()
    {
        var store = new InMemoryRefreshTokenService<long>(NullLogger<InMemoryRefreshTokenService<long>>.Instance);
        var family = Guid.NewGuid();
        var original = Token("original", family, "phone");
        await store.StoreAsync(original);
        var rotated = Token("rotated", family, "phone");
        await store.RotateAsync(Presented(original), rotated);

        var replay = Presented(original);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.RotateAsync(replay, Token("attacker", family, "phone")));

        Assert.Empty(await store.ListActiveAsync(7));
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
}
