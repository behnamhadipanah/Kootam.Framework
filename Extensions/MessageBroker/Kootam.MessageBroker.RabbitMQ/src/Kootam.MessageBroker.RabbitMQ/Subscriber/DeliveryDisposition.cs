namespace Kootam.MessageBroker.RabbitMQ.Subscriber;

/// <summary>Decides whether a failed delivery is retried or copied to the dead-letter queue.</summary>
public static class DeliveryDisposition
{
    public const string RetryHeader = "x-retry-count";

    public const string ErrorHeader = "x-error";

    public static int ReadAttempt(IDictionary<string, object?>? headers)
    {
        if (headers is null || !headers.TryGetValue(RetryHeader, out var raw) || raw is null)
            return 0;

        return raw switch
        {
            int value => value,
            long value => (int)value,
            byte[] bytes when int.TryParse(System.Text.Encoding.UTF8.GetString(bytes), out var parsed) => parsed,
            _ when int.TryParse(raw.ToString(), out var parsed) => parsed,
            _ => 0
        };
    }

    /// <summary>True when this failure should park the original body on the dead-letter queue.</summary>
    public static bool ShouldDeadLetter(int attemptsAlreadyMade, int maxDeliveryAttempts)
        => attemptsAlreadyMade + 1 >= Math.Max(1, maxDeliveryAttempts);
}
