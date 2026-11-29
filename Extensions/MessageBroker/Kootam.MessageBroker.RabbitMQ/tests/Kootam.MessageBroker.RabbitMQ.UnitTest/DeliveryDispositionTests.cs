using Kootam.MessageBroker.RabbitMQ.Subscriber;
using Xunit;

namespace Kootam.MessageBroker.RabbitMQ.UnitTest;

public class DeliveryDispositionTests
{
    [Fact]
    public void Poison_message_is_dead_lettered_after_the_attempt_limit()
    {
        Assert.False(DeliveryDisposition.ShouldDeadLetter(0, 3));
        Assert.False(DeliveryDisposition.ShouldDeadLetter(1, 3));
        Assert.True(DeliveryDisposition.ShouldDeadLetter(2, 3));
    }

    [Fact]
    public void Retry_count_is_read_from_the_header()
    {
        var headers = new Dictionary<string, object?> { [DeliveryDisposition.RetryHeader] = 4 };
        Assert.Equal(4, DeliveryDisposition.ReadAttempt(headers));
        Assert.Equal(0, DeliveryDisposition.ReadAttempt(null));
    }

    [Fact]
    public void Retry_delay_follows_the_configured_tiers()
    {
        int[] delays = [5, 30, 120];
        Assert.Equal(TimeSpan.FromSeconds(5), DeliveryDisposition.DelayForAttempt(1, delays));
        Assert.Equal(TimeSpan.FromSeconds(30), DeliveryDisposition.DelayForAttempt(2, delays));
        Assert.Equal(TimeSpan.FromSeconds(120), DeliveryDisposition.DelayForAttempt(3, delays));
        Assert.Equal(TimeSpan.FromSeconds(120), DeliveryDisposition.DelayForAttempt(4, delays));
        Assert.Equal(TimeSpan.Zero, DeliveryDisposition.DelayForAttempt(1, []));
        Assert.Equal("orders.retry.30", DeliveryDisposition.RetryQueueName("orders", TimeSpan.FromSeconds(30)));
        Assert.Equal("orders", DeliveryDisposition.RetryQueueName("orders", TimeSpan.Zero));
    }
}
