using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Kootam.Payments.Flonixo;

/// <summary>
/// Verifies webhook deliveries. Pass the raw request body exactly as received, before any JSON
/// parsing, together with the <c>Flonixo-Signature</c> header and the endpoint's signing secret.
/// </summary>
public static class FlonixoWebhooks
{
    /// <summary>The signature header.</summary>
    public const string SignatureHeader = "Flonixo-Signature";

    /// <summary>How far the signed timestamp may be from your clock. Five minutes, as the API documents.</summary>
    public static readonly TimeSpan DefaultTolerance = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Checks the signature and timestamp, then parses the event. Throws
    /// <see cref="FlonixoSignatureException"/> if either fails: answer 400 and ignore the body.
    /// Deliveries are at least once, so drop an <see cref="WebhookEvent.Id"/> you already handled.
    /// </summary>
    public static WebhookEvent ConstructEvent(ReadOnlySpan<byte> rawBody, string? signatureHeader, string secret, TimeSpan? tolerance = null, DateTimeOffset? now = null)
    {
        if (!VerifySignature(rawBody, signatureHeader, secret, tolerance, now))
        {
            throw new FlonixoSignatureException("The webhook signature is missing, wrong, or too old.");
        }

        try
        {
            return JsonSerializer.Deserialize<WebhookEvent>(rawBody, FlonixoJson.Webhooks)
                ?? throw new FlonixoSignatureException("The webhook body is empty.");
        }
        catch (JsonException exception)
        {
            throw new FlonixoException("The webhook body is not a Flonixo event.", exception);
        }
    }

    /// <inheritdoc cref="ConstructEvent(ReadOnlySpan{byte}, string?, string, TimeSpan?, DateTimeOffset?)"/>
    public static WebhookEvent ConstructEvent(string rawBody, string? signatureHeader, string secret, TimeSpan? tolerance = null, DateTimeOffset? now = null)
    {
        ArgumentNullException.ThrowIfNull(rawBody);
        return ConstructEvent(Encoding.UTF8.GetBytes(rawBody), signatureHeader, secret, tolerance, now);
    }

    /// <summary>
    /// True when one of the header's <c>v1</c> signatures is the HMAC-SHA256 of <c>"{t}." + body</c>
    /// under <paramref name="secret"/> (compared in constant time) and <c>t</c> is within the
    /// tolerance of <paramref name="now"/>.
    /// </summary>
    public static bool VerifySignature(ReadOnlySpan<byte> rawBody, string? signatureHeader, string secret, TimeSpan? tolerance = null, DateTimeOffset? now = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(secret);
        if (string.IsNullOrWhiteSpace(signatureHeader))
        {
            return false;
        }

        long? timestamp = null;
        var signatures = new List<byte[]>();
        foreach (var part in signatureHeader.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = part.IndexOf('=', StringComparison.Ordinal);
            if (separator <= 0)
            {
                continue;
            }

            var name = part[..separator];
            var value = part[(separator + 1)..];
            if (name == "t" && long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
            {
                timestamp = parsed;
            }
            else if (name == "v1")
            {
                signatures.Add(Encoding.ASCII.GetBytes(value));
            }
        }

        if (timestamp is not { } t || signatures.Count == 0)
        {
            return false;
        }

        var clock = now ?? DateTimeOffset.UtcNow;
        if ((clock - DateTimeOffset.FromUnixTimeSeconds(t)).Duration() > (tolerance ?? DefaultTolerance))
        {
            return false;
        }

        var expected = Encoding.ASCII.GetBytes(Compute(secret, t, rawBody));
        var matched = false;
        foreach (var signature in signatures)
        {
            matched |= CryptographicOperations.FixedTimeEquals(expected, signature);
        }

        return matched;
    }

    /// <summary>
    /// Builds a signature header the way the platform does. For your tests only: it lets you
    /// send signed sample events to your own webhook handler.
    /// </summary>
    public static string Sign(ReadOnlySpan<byte> rawBody, string secret, DateTimeOffset at)
    {
        ArgumentException.ThrowIfNullOrEmpty(secret);
        var t = at.ToUnixTimeSeconds();
        return string.Create(CultureInfo.InvariantCulture, $"t={t},v1={Compute(secret, t, rawBody)}");
    }

    private static string Compute(string secret, long timestamp, ReadOnlySpan<byte> body)
    {
        var prefix = Encoding.ASCII.GetBytes(timestamp.ToString(CultureInfo.InvariantCulture) + ".");
        var message = new byte[prefix.Length + body.Length];
        prefix.CopyTo(message, 0);
        body.CopyTo(message.AsSpan(prefix.Length));
        return Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), message)).ToLowerInvariant();
    }
}

/// <summary>Known webhook event types. Within v1 the API may add more; ignore types you don't handle.</summary>
public static class WebhookEventTypes
{
#pragma warning disable CS1591 // The names say what they are.
    public const string InvoiceCreated = "invoice.created";
    public const string InvoicePartiallyPaid = "invoice.partially_paid";
    public const string InvoicePaid = "invoice.paid";
    public const string InvoiceOverpaid = "invoice.overpaid";
    public const string InvoiceUnderpaid = "invoice.underpaid";
    public const string InvoiceExpired = "invoice.expired";
    public const string InvoiceCancelled = "invoice.cancelled";
    public const string RefundRequested = "refund.requested";
    public const string RefundAwaitingDestination = "refund.awaiting_destination";
    public const string RefundInReview = "refund.in_review";
    public const string RefundPendingApproval = "refund.pending_approval";
    public const string RefundApproved = "refund.approved";
    public const string RefundAwaitingSigner = "refund.awaiting_signer";
    public const string RefundRejected = "refund.rejected";
    public const string RefundCancelled = "refund.cancelled";
    public const string RefundFailed = "refund.failed";
    public const string RefundCompleted = "refund.completed";
    public const string PayoutRequested = "payout.requested";
    public const string PayoutInReview = "payout.in_review";
    public const string PayoutAwaitingSigner = "payout.awaiting_signer";
    public const string PayoutCompleted = "payout.completed";
    public const string PayoutFailed = "payout.failed";
    public const string PayoutRejected = "payout.rejected";
    public const string PayoutCancelled = "payout.cancelled";
    public const string AutoConversionConverted = "auto_conversion.converted";
    public const string AutoConversionSkipped = "auto_conversion.skipped";
    public const string AutoConversionFailed = "auto_conversion.failed";
    public const string StaticWalletCreated = "static_wallet.created";
    public const string StaticWalletBlocked = "static_wallet.blocked";
    public const string StaticWalletUnblocked = "static_wallet.unblocked";
    public const string StaticWalletPaymentPending = "static_wallet.payment_pending";
    public const string StaticWalletPaymentPaid = "static_wallet.payment_paid";
    public const string StaticWalletPaymentHeld = "static_wallet.payment_held";
    public const string StaticWalletPaymentDropped = "static_wallet.payment_dropped";
    public const string StaticWalletPaymentReversed = "static_wallet.payment_reversed";
    public const string WebhookTest = "webhook.test";
#pragma warning restore CS1591
}

/// <summary>A verified webhook event.</summary>
/// <param name="Id">Same on every delivery of the event: use it to drop duplicates.</param>
/// <param name="Type">For example <c>invoice.paid</c>.</param>
/// <param name="Version">Payload version.</param>
/// <param name="CreatedAt">When the event happened. Events can arrive out of order.</param>
/// <param name="WorkspaceId">The workspace.</param>
/// <param name="Data">The event data; read it with <see cref="InvoiceData"/>, <see cref="RefundData"/>, <see cref="StaticWalletData"/>, <see cref="PayoutData"/> or <see cref="AutoConversionData"/>.</param>
public sealed record WebhookEvent(string Id, string Type, int Version, DateTimeOffset CreatedAt, Guid WorkspaceId, JsonElement Data)
{
    /// <summary>The data of an <c>invoice.*</c> event.</summary>
    public InvoiceEventData InvoiceData()
        => Type.StartsWith("invoice.", StringComparison.Ordinal)
            ? Data.Deserialize<InvoiceEventData>(FlonixoJson.Webhooks)!
            : throw new InvalidOperationException($"{Type} is not an invoice event.");

    /// <summary>The data of a <c>refund.*</c> event.</summary>
    public RefundEventData RefundData()
        => Type.StartsWith("refund.", StringComparison.Ordinal)
            ? Data.Deserialize<RefundEventData>(FlonixoJson.Webhooks)!
            : throw new InvalidOperationException($"{Type} is not a refund event.");

    /// <summary>The data of a <c>static_wallet.*</c> event.</summary>
    public StaticWalletEventData StaticWalletData()
        => Type.StartsWith("static_wallet.", StringComparison.Ordinal)
            ? Data.Deserialize<StaticWalletEventData>(FlonixoJson.Webhooks)!
            : throw new InvalidOperationException($"{Type} is not a static wallet event.");

    /// <summary>The data of a <c>payout.*</c> event.</summary>
    public PayoutEventData PayoutData()
        => Type.StartsWith("payout.", StringComparison.Ordinal)
            ? Data.Deserialize<PayoutEventData>(FlonixoJson.Webhooks)!
            : throw new InvalidOperationException($"{Type} is not a payout event.");

    /// <summary>The data of an <c>auto_conversion.*</c> event.</summary>
    public AutoConversionEventData AutoConversionData()
        => Type.StartsWith("auto_conversion.", StringComparison.Ordinal)
            ? Data.Deserialize<AutoConversionEventData>(FlonixoJson.Webhooks)!
            : throw new InvalidOperationException($"{Type} is not an auto-conversion event.");
}

/// <summary>The data of an <c>invoice.*</c> event.</summary>
public sealed record InvoiceEventData(
    Guid InvoiceId,
    Guid WorkspaceId,
    Guid WalletId,
    string Status,
    string? PreviousStatus,
    string AssetCode,
    string Network,
    decimal Amount,
    decimal CreditedAmount,
    string? MerchantReference,
    string Reason,
    Guid? ObservationId,
    DateTimeOffset OccurredAt);

/// <summary>The data of a <c>refund.*</c> event.</summary>
public sealed record RefundEventData(
    Guid RefundId,
    Guid InvoiceId,
    Guid WorkspaceId,
    Guid WalletId,
    string Status,
    string? PreviousStatus,
    string AssetCode,
    string Network,
    decimal Amount,
    string Reason,
    DateTimeOffset OccurredAt);

/// <summary>
/// The data of a <c>static_wallet.*</c> event. The payment fields are set for the
/// <c>static_wallet.payment_*</c> types; fee and net once the top-up is credited.
/// </summary>
public sealed record StaticWalletEventData(
    Guid StaticWalletId,
    Guid WorkspaceId,
    Guid WalletId,
    string OrderId,
    string Status,
    string AssetCode,
    string Network,
    string Address,
    Guid? ObservationId,
    string? TransactionHash,
    string? PaymentAssetCode,
    decimal? Amount,
    decimal? FeeAmount,
    decimal? NetAmount,
    string? HoldReason,
    DateTimeOffset OccurredAt);

/// <summary>The data of a <c>payout.*</c> event. <see cref="TransactionHash"/> is set once it is sent.</summary>
public sealed record PayoutEventData(
    Guid PayoutId,
    Guid WorkspaceId,
    Guid WalletId,
    string OrderId,
    string Status,
    string? PreviousStatus,
    string AssetCode,
    string Network,
    decimal Amount,
    decimal NetworkFee,
    string NetworkFeePaidBy,
    decimal RecipientReceives,
    string DestinationAddress,
    string? TransactionHash,
    string? FailureCode,
    string Reason,
    DateTimeOffset OccurredAt);

/// <summary>The data of an <c>auto_conversion.*</c> event. Sold and bought are set for <c>auto_conversion.converted</c>.</summary>
public sealed record AutoConversionEventData(
    Guid ConversionId,
    Guid WorkspaceId,
    Guid WalletId,
    Guid ObservationId,
    string Source,
    Guid SourceId,
    string Status,
    string SellAsset,
    string BuyAsset,
    decimal SellAmount,
    decimal? SoldAmount,
    decimal? BoughtAmount,
    Guid? SwapId,
    string? FailureCode,
    DateTimeOffset OccurredAt);
