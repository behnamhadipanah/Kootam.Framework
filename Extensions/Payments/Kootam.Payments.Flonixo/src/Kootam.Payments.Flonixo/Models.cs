using System.Text.Json.Serialization;

namespace Kootam.Payments.Flonixo;

/// <summary>
/// Known values of <see cref="Checkout.State"/>. The API may add values within v1, so treat any
/// other value as "not paid".
/// </summary>
public static class CheckoutStates
{
    /// <summary>Waiting for payment, confirmations, or the rest of the amount.</summary>
    public const string Pending = "Pending";

    /// <summary>Paid in full and credited (also when overpaid).</summary>
    public const string Paid = "Paid";

    /// <summary>Expired, or underpaid when it expired.</summary>
    public const string Expired = "Expired";

    /// <summary>A payment is held for an operator.</summary>
    public const string Review = "Review";

    /// <summary>Cancelled.</summary>
    public const string Cancelled = "Cancelled";
}

/// <summary>How the payer sees the checkout.</summary>
public static class CheckoutModes
{
    /// <summary>The payer opens the platform's checkout page.</summary>
    public const string Hosted = "Hosted";

    /// <summary>The platform's checkout page in a frame on the merchant's site.</summary>
    public const string Embedded = "Embedded";
}

/// <summary>Who pays a refund's network fee.</summary>
public static class RefundNetworkFees
{
    /// <summary>Taken from your wallet on top of the amount; the payer receives the full amount.</summary>
    public const string Merchant = "Merchant";

    /// <summary>Deducted from the amount; the payer receives the amount less the fee.</summary>
    public const string Payer = "Payer";
}

/// <summary>Where a refund is sent.</summary>
public static class RefundDestinations
{
    /// <summary>Back to the address that sent the payment.</summary>
    public const string Original = "Original";

    /// <summary>The payer gives and confirms a new address through a one-time link.</summary>
    public const string New = "New";
}

/// <summary>Creates a checkout. Every value is checked again by the server.</summary>
public sealed record CreateCheckoutRequest
{
    /// <summary>The merchant wallet that is credited.</summary>
    public required Guid WalletId { get; init; }

    /// <summary>For example <c>USDT</c> or <c>ETH</c>.</summary>
    public required string AssetCode { get; init; }

    /// <summary>For example <c>Ethereum</c> or <c>Tron</c>.</summary>
    public required string Network { get; init; }

    /// <summary>The amount due. Sent as a decimal string; never a float.</summary>
    public required decimal Amount { get; init; }

    /// <summary>Your order reference. It comes back on the checkout and in webhooks.</summary>
    public string? MerchantReference { get; init; }

    /// <summary><see cref="CheckoutModes.Hosted"/> (default) or <see cref="CheckoutModes.Embedded"/>.</summary>
    public string Mode { get; init; } = CheckoutModes.Hosted;
}

/// <summary>The checkout and its invoice as the platform holds them. This is the proof of payment.</summary>
public sealed record Checkout(
    string CheckoutId,
    Guid InvoiceId,
    string Mode,
    string State,
    string InvoiceStatus,
    string AssetCode,
    string Network,
    decimal Amount,
    decimal CreditedAmount,
    decimal FeeTotal,
    decimal NetCreditedAmount,
    string DepositAddress,
    string? DepositMemo,
    DateTimeOffset ExpiresAt,
    string? MerchantReference,
    IReadOnlyList<CheckoutPayment> Payments)
{
    /// <summary>
    /// True when the platform says the invoice is paid. Only trust this on a checkout you fetched
    /// from the API on your server, never on anything a browser sent you.
    /// </summary>
    [JsonIgnore]
    public bool IsPaid => State == CheckoutStates.Paid;
}

/// <summary>An on-chain payment seen for a checkout.</summary>
public sealed record CheckoutPayment(
    Guid ObservationId,
    string TransactionHash,
    string AssetCode,
    decimal Amount,
    decimal? FeeAmount,
    decimal? NetAmount,
    string Status,
    bool Credited,
    string Review,
    string? ReviewReason,
    string? PayerAddress);

/// <summary>Requests a refund of a credited payment.</summary>
public sealed record CreateRefundRequest
{
    /// <summary>The invoice that was paid.</summary>
    public required Guid InvoiceId { get; init; }

    /// <summary>The payment to refund (<see cref="CheckoutPayment.ObservationId"/>).</summary>
    public required Guid ObservationId { get; init; }

    /// <summary>The amount to refund; null refunds everything left on the payment.</summary>
    public decimal? Amount { get; init; }

    /// <summary><see cref="RefundDestinations.Original"/> (default) or <see cref="RefundDestinations.New"/>.</summary>
    public string Destination { get; init; } = RefundDestinations.Original;

    /// <summary>A note kept with the refund.</summary>
    public string? Note { get; init; }

    /// <summary>Who pays the network fee: <see cref="RefundNetworkFees.Merchant"/> (default) or <see cref="RefundNetworkFees.Payer"/>.</summary>
    public string NetworkFee { get; init; } = RefundNetworkFees.Merchant;
}

/// <summary>A refund as the merchant sees it.</summary>
public sealed record Refund(
    Guid RefundId,
    Guid InvoiceId,
    Guid ObservationId,
    string AssetCode,
    string Network,
    decimal Amount,
    bool Full,
    string DestinationKind,
    string? DestinationAddress,
    string Status,
    string? ReviewReason,
    string? ReviewCode,
    string? MerchantNote,
    Guid RequestedBy,
    DateTimeOffset RequestedAt,
    Guid? ApprovedBy,
    DateTimeOffset? ApprovedAt,
    DateTimeOffset? ConfirmationExpiresAt,
    string? DestinationConfirmationToken,
    IReadOnlyList<RefundTransition> History,
    decimal NetworkFee,
    string NetworkFeePaidBy,
    decimal PayerReceives);

/// <summary>One step in a refund's history.</summary>
public sealed record RefundTransition(string? FromStatus, string ToStatus, string Reason, Guid? ActorId, string? Note, DateTimeOffset At);

/// <summary>Requests a payout from your wallet to an external address.</summary>
public sealed record CreatePayoutRequest
{
    /// <summary>Your wallet that pays.</summary>
    public required Guid WalletId { get; init; }

    /// <summary>For example <c>USDT</c>.</summary>
    public required string AssetCode { get; init; }

    /// <summary>For example <c>Tron</c>.</summary>
    public required string Network { get; init; }

    /// <summary>The amount to pay out.</summary>
    public required decimal Amount { get; init; }

    /// <summary>The recipient's address on <see cref="Network"/>.</summary>
    public required string Address { get; init; }

    /// <summary>Your id for the payout: 1 to 100 letters, digits, <c>-</c> or <c>_</c>. Unique in the workspace.</summary>
    public required string OrderId { get; init; }

    /// <summary>Who pays the network fee: <see cref="RefundNetworkFees.Merchant"/> (default, added on top) or <see cref="RefundNetworkFees.Payer"/> (deducted from the amount).</summary>
    public string NetworkFee { get; init; } = RefundNetworkFees.Merchant;

    /// <summary>A note kept with the payout.</summary>
    public string? Note { get; init; }
}

/// <summary>Payout states.</summary>
public static class PayoutStates
{
    /// <summary>Accepted; the risk rules have not decided yet.</summary>
    public const string Requested = "Requested";

    /// <summary>Held for a compliance review. Nothing is reserved yet.</summary>
    public const string InReview = "InReview";

    /// <summary>Funds reserved; waiting to be signed and sent.</summary>
    public const string AwaitingSigner = "AwaitingSigner";

    /// <summary>Confirmed on chain.</summary>
    public const string Completed = "Completed";

    /// <summary>Not sent (for example <c>insufficient_balance</c>); any reservation is released.</summary>
    public const string Failed = "Failed";

    /// <summary>Refused by compliance.</summary>
    public const string Rejected = "Rejected";

    /// <summary>Cancelled by you before it was sent.</summary>
    public const string Cancelled = "Cancelled";
}

/// <summary>A payout. <see cref="History"/> is empty in lists.</summary>
public sealed record Payout(
    Guid PayoutId,
    Guid WalletId,
    string OrderId,
    string AssetCode,
    string Network,
    decimal Amount,
    decimal NetworkFee,
    string NetworkFeePaidBy,
    decimal RecipientReceives,
    string DestinationAddress,
    string Status,
    string? ReviewCode,
    string? FailureCode,
    string? TransactionHash,
    string? Note,
    Guid RequestedBy,
    DateTimeOffset RequestedAt,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<PayoutTransition> History);

/// <summary>One step in a payout's history.</summary>
public sealed record PayoutTransition(string? FromStatus, string ToStatus, string Reason, Guid? ActorId, string? Note, DateTimeOffset At);

/// <summary>Creates (or returns) the static wallet of one of your customers.</summary>
public sealed record CreateStaticWalletRequest
{
    /// <summary>Your wallet that is credited.</summary>
    public required Guid WalletId { get; init; }

    /// <summary>For example <c>USDT</c>.</summary>
    public required string AssetCode { get; init; }

    /// <summary>For example <c>Tron</c>.</summary>
    public required string Network { get; init; }

    /// <summary>Your id for the customer: 1 to 100 letters, digits, <c>-</c> or <c>_</c>. Unique in the workspace.</summary>
    public required string OrderId { get; init; }
}

/// <summary>Static wallet states.</summary>
public static class StaticWalletStates
{
    /// <summary>Every confirmed top-up is credited.</summary>
    public const string Active = "Active";

    /// <summary>New top-ups are held.</summary>
    public const string Blocked = "Blocked";
}

/// <summary>A permanent deposit address for one of your customers. <see cref="Payments"/> is empty in lists.</summary>
public sealed record StaticWallet(
    Guid StaticWalletId,
    Guid WalletId,
    string OrderId,
    string AssetCode,
    string Network,
    string Address,
    string? Memo,
    string Status,
    decimal CreditedAmount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? BlockedAt,
    IReadOnlyList<StaticWalletPayment> Payments);

/// <summary>One top-up of a static wallet. Fee and net are set once it is credited.</summary>
public sealed record StaticWalletPayment(
    Guid ObservationId,
    string TransactionHash,
    string AssetCode,
    decimal Amount,
    string Status,
    bool Credited,
    string? HoldReason,
    decimal? FeeAmount,
    decimal? NetAmount,
    string? PayerAddress,
    DateTimeOffset ObservedAt,
    DateTimeOffset? ConfirmedAt);

/// <summary>A wallet's auto-convert rule. Payments credited before <see cref="EnabledAt"/> are not converted.</summary>
public sealed record AutoConvertRule(Guid WalletId, string TargetAsset, bool Enabled, DateTimeOffset EnabledAt, DateTimeOffset ChangedAt);

/// <summary>Auto-conversion states.</summary>
public static class AutoConversionStates
{
    /// <summary>Recorded; the swap has not run yet or will be retried.</summary>
    public const string Pending = "Pending";

    /// <summary>The swap is running.</summary>
    public const string Submitted = "Submitted";

    /// <summary>Sold; the bought amount is in the wallet.</summary>
    public const string Converted = "Converted";

    /// <summary>Not converted for a reason that will not change; the payment stays in its own asset.</summary>
    public const string Skipped = "Skipped";

    /// <summary>Not converted after the retries, or the swap failed; the payment stays in its own asset.</summary>
    public const string Failed = "Failed";
}

/// <summary>One credited payment's conversion. Sold and bought are set once it is converted.</summary>
public sealed record AutoConversion(
    Guid ConversionId,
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
    DateTimeOffset CreatedAt,
    DateTimeOffset? CompletedAt);
