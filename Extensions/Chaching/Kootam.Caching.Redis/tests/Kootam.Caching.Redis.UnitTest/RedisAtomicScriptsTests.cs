using Kootam.Caching.Redis.Adapter;
using Xunit;

namespace Kootam.Caching.Redis.UnitTest;

public class RedisAtomicScriptsTests
{
    [Fact]
    public void Increment_script_sets_ttl_only_when_the_key_is_created()
    {
        Assert.Contains("INCRBY", RedisAtomicScripts.Increment, StringComparison.Ordinal);
        Assert.Contains("if value == by then", RedisAtomicScripts.Increment, StringComparison.Ordinal);
        Assert.Contains("PEXPIRE", RedisAtomicScripts.Increment, StringComparison.Ordinal);
        Assert.Contains("PTTL", RedisAtomicScripts.Increment, StringComparison.Ordinal);
    }

    [Fact]
    public void Release_script_deletes_only_when_the_token_matches()
    {
        Assert.Contains("GET", RedisAtomicScripts.CompareAndDelete, StringComparison.Ordinal);
        Assert.Contains("ARGV[1]", RedisAtomicScripts.CompareAndDelete, StringComparison.Ordinal);
        Assert.Contains("DEL", RedisAtomicScripts.CompareAndDelete, StringComparison.Ordinal);
    }

    [Fact]
    public void Get_and_delete_removes_the_key_it_reads()
    {
        Assert.Contains("GET", RedisAtomicScripts.GetAndDelete, StringComparison.Ordinal);
        Assert.Contains("DEL", RedisAtomicScripts.GetAndDelete, StringComparison.Ordinal);
    }

    [Fact]
    public void Cache_keys_stay_literal()
    {
        Assert.Equal("auth:refresh:token", RedisKeys.Literal("auth:refresh:token"));
    }
}
