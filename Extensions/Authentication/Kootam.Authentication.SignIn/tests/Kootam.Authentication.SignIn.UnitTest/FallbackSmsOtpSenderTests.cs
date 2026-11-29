using Kootam.Sms;
using Microsoft.Extensions.Options;
using Xunit;

namespace Kootam.Authentication.SignIn.UnitTest;

public class FallbackSmsOtpSenderTests
{
    [Fact]
    public async Task Fallback_uses_the_next_sender_and_opens_the_circuit()
    {
        var clock = new MutableClock(DateTimeOffset.UtcNow);
        var first = new ScriptedSender { Failures = 3 };
        var second = new ScriptedSender();
        var sender = new FallbackSmsOtpSender(
            [first, second],
            Options.Create(new SmsFallbackOptions { FailuresBeforeOpen = 2, OpenSeconds = 30 }),
            clock);

        await sender.SendOtpAsync("+989120000000", "123456");
        await sender.SendOtpAsync("+989120000000", "123456");
        await sender.SendOtpAsync("+989120000000", "123456");

        Assert.Equal(2, first.Calls);
        Assert.Equal(3, second.Calls);

        clock.Move(TimeSpan.FromSeconds(31));
        await sender.SendOtpAsync("+989120000000", "123456");
        Assert.Equal(3, first.Calls);
    }

    private sealed class ScriptedSender : ISmsOtpSender
    {
        public int Calls { get; private set; }
        public int Failures { get; set; }

        public Task SendOtpAsync(string phoneNumber, string code, CancellationToken cancellationToken = default)
        {
            Calls++;
            if (Failures > 0)
            {
                Failures--;
                throw new InvalidOperationException("provider down");
            }

            return Task.CompletedTask;
        }
    }

    private sealed class MutableClock(DateTimeOffset utcNow) : TimeProvider
    {
        private DateTimeOffset utcNow = utcNow;
        public void Move(TimeSpan by) => utcNow = utcNow.Add(by);
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}