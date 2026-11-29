namespace Kootam.Outbox;

/// <summary>Row in <c>InboxMessages</c>. <see cref="MessageId"/> and <see cref="ConsumerName"/> are unique together.</summary>
public sealed class InboxMessage
{
    public Guid MessageId { get; set; }

    public string ConsumerName { get; set; } = string.Empty;

    public DateTime ProcessedAtUtc { get; set; }
}
