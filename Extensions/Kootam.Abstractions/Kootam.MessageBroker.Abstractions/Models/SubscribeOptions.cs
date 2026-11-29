namespace Kootam.MessageBroker.Abstractions.Models;

public class SubscribeOptions
{
    public string? Exchange { get; set; }
    public string ExchangeType { get; set; } = "direct";
    public string RoutingKey { get; set; } = string.Empty;
    public bool AutoAck { get; set; } = false;
    public ushort PrefetchCount { get; set; } = 1;
    public bool Durable { get; set; } = true;
    public bool Exclusive { get; set; } = false;
    public bool AutoDelete { get; set; } = false;

    /// <summary>Number of consumers started for the queue. Default is 1.</summary>
    public int ConsumerCount { get; set; } = 1;

    /// <summary>Handler failures before the original body is published to the dead-letter queue.</summary>
    public int MaxDeliveryAttempts { get; set; } = 5;

    /// <summary>
    /// Delay in seconds before each retry, selected by the attempt number.
    /// The last value is reused for later attempts. An empty list republishes immediately.
    /// Each positive value declares <c>{queue}.retry.{seconds}</c> with that message TTL, dead-lettering back to the main queue.
    /// </summary>
    public int[] RetryDelaysSeconds { get; set; } = [5, 30, 120];
}