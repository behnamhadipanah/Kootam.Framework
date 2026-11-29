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
}
