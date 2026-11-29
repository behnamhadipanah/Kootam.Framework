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

    /// <summary>
    /// Delay before retry number <paramref name="nextAttempt"/> (1 is the first retry).
    /// Uses the last configured delay when the attempt is past the list. An empty list waits zero.
    /// </summary>
    public static TimeSpan DelayForAttempt(int nextAttempt, IReadOnlyList<int>? delaysSeconds)
    {
        if (delaysSeconds is null || delaysSeconds.Count == 0 || nextAttempt <= 0)
            return TimeSpan.Zero;

        var index = Math.Min(nextAttempt - 1, delaysSeconds.Count - 1);
        var seconds = delaysSeconds[index];
        return seconds <= 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(seconds);
    }

    /// <summary>Queue that holds a message until <paramref name="delay"/> elapses. A zero delay is the main queue.</summary>
    public static string RetryQueueName(string queueName, TimeSpan delay)
        => delay <= TimeSpan.Zero
            ? queueName
            : $"{queueName}.retry.{(int)delay.TotalSeconds}";
}
