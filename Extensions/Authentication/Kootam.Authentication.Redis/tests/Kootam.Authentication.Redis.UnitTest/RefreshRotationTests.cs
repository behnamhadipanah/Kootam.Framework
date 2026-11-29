using Kootam.Authentication.Abstractions.Models;
using Kootam.Authentication.Redis.Services;
using Xunit;

namespace Kootam.Authentication.Redis.UnitTest;

public class RefreshRotationTests
{
    [Fact]
    public void Leeway_accepts_a_repeat_and_rejects_a_later_one()
    {
        var rotatedAt = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
        Assert.True(RefreshTokenReuse.IsWithinLeeway(rotatedAt, rotatedAt.AddSeconds(30), 30));
        Assert.False(RefreshTokenReuse.IsWithinLeeway(rotatedAt, rotatedAt.AddSeconds(31), 30));
        Assert.False(RefreshTokenReuse.IsWithinLeeway(rotatedAt, rotatedAt, 0));
    }

    [Fact]
    public void Rotation_script_commits_only_when_the_stored_token_is_unchanged()
    {
        Assert.Contains("if current ~= ARGV[1] then", RefreshRotationScript.CompareAndSet, StringComparison.Ordinal);
        Assert.Contains("return { 'changed' }", RefreshRotationScript.CompareAndSet, StringComparison.Ordinal);
        Assert.Contains("return { 'rotated' }", RefreshRotationScript.CompareAndSet, StringComparison.Ordinal);
        Assert.Contains("SADD", RefreshRotationScript.CompareAndSet, StringComparison.Ordinal);
    }
}
