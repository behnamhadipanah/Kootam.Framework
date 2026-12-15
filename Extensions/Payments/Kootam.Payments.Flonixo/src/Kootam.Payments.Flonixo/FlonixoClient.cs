namespace Kootam.Payments.Flonixo;

/// <summary>
/// The Flonixo merchant API (v1) for one workspace. Use it from your server only. One instance
/// can be shared by all threads; when you pass your own <see cref="HttpClient"/> (for example from
/// <c>IHttpClientFactory</c>), the client does not dispose it.
/// </summary>
public sealed class FlonixoClient : IDisposable
{
    private readonly HttpClient http;
    private readonly bool ownsHttp;

    /// <summary>Creates a client.</summary>
    public FlonixoClient(FlonixoClientOptions options, HttpClient? httpClient = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        ownsHttp = httpClient is null;
        http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        var transport = new Transport(http, options, Random.Shared.NextDouble);
        var root = $"api/v1/business-workspaces/{options.WorkspaceId:D}";
        Checkouts = new CheckoutsClient(transport, root);
        Refunds = new RefundsClient(transport, root);
        Payouts = new PayoutsClient(transport, root);
        AutoConvert = new AutoConvertClient(transport, root);
        StaticWallets = new StaticWalletsClient(transport, root);
    }

    /// <summary>Checkouts (invoices that a payer pays).</summary>
    public CheckoutsClient Checkouts { get; }

    /// <summary>Refunds of credited payments.</summary>
    public RefundsClient Refunds { get; }

    /// <summary>Static wallets: a permanent deposit address for each of your customers.</summary>
    public StaticWalletsClient StaticWallets { get; }

    /// <summary>Payouts: send crypto from your wallet to an external address.</summary>
    public PayoutsClient Payouts { get; }

    /// <summary>Auto-convert: sell every credited payment of a wallet for one asset.</summary>
    public AutoConvertClient AutoConvert { get; }

    /// <inheritdoc />
    public void Dispose()
    {
        if (ownsHttp)
        {
            http.Dispose();
        }
    }
}

/// <summary>Creates and reads checkouts. Needs a key with <c>checkouts:write</c> / <c>checkouts:read</c>.</summary>
public sealed class CheckoutsClient
{
    private readonly Transport transport;
    private readonly string root;

    internal CheckoutsClient(Transport transport, string root)
    {
        this.transport = transport;
        this.root = root;
    }

    /// <summary>
    /// Creates a checkout. Pass a stable <paramref name="idempotencyKey"/> (for example your order
    /// id) so that a retry, even from another process, returns the same checkout instead of a
    /// second invoice. Without one, the SDK makes a key for this call and reuses it on its own
    /// retries. The same key with a different request fails with
    /// <see cref="FlonixoConflictException.IsIdempotencyKeyReused"/>.
    /// </summary>
    public Task<Checkout> CreateAsync(CreateCheckoutRequest request, string? idempotencyKey = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Amount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(request), "The amount must be positive.");
        }

        Idempotency.Check(idempotencyKey);
        return transport.PostAsync<Checkout>($"{root}/checkouts", request, idempotencyKey ?? Transport.NewIdempotencyKey(), cancellationToken);
    }

    /// <summary>
    /// Reads a checkout from the platform. This is how your server confirms a payment: check
    /// <see cref="Checkout.IsPaid"/> on the result, never a redirect or a message from the browser.
    /// </summary>
    public Task<Checkout> GetAsync(string checkoutId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(checkoutId);
        return transport.GetAsync<Checkout>($"{root}/checkouts/{Uri.EscapeDataString(checkoutId)}", cancellationToken);
    }
}

/// <summary>Requests and reads refunds. Needs a key with <c>refunds:write</c> / <c>refunds:read</c>.</summary>
/// <remarks>Approving, executing and cancelling refunds stay with workspace owners and admins in the portal.</remarks>
public sealed class RefundsClient
{
    private readonly Transport transport;
    private readonly string root;

    internal RefundsClient(Transport transport, string root)
    {
        this.transport = transport;
        this.root = root;
    }

    /// <summary>
    /// Requests a refund. Pass a stable <paramref name="idempotencyKey"/> (for example your return
    /// id) so that a retry never requests a second refund. Without one, the SDK makes a key for
    /// this call and reuses it on its own retries.
    /// </summary>
    public Task<Refund> CreateAsync(CreateRefundRequest request, string? idempotencyKey = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Amount is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(request), "The amount must be positive, or null for a full refund.");
        }

        Idempotency.Check(idempotencyKey);
        return transport.PostAsync<Refund>($"{root}/refunds", request, idempotencyKey ?? Transport.NewIdempotencyKey(), cancellationToken);
    }

    /// <summary>Reads a refund.</summary>
    public Task<Refund> GetAsync(Guid refundId, CancellationToken cancellationToken = default)
        => transport.GetAsync<Refund>($"{root}/refunds/{refundId:D}", cancellationToken);

    /// <summary>Lists the refunds of an invoice.</summary>
    public Task<IReadOnlyList<Refund>> ListForInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken = default)
        => transport.GetAsync<IReadOnlyList<Refund>>($"{root}/invoices/{invoiceId:D}/refunds", cancellationToken);
}

/// <summary>
/// Creates, reads, blocks and unblocks static wallets. Needs a key with <c>static-wallets:write</c> /
/// <c>static-wallets:read</c>.
/// </summary>
public sealed class StaticWalletsClient
{
    private readonly Transport transport;
    private readonly string root;

    internal StaticWalletsClient(Transport transport, string root)
    {
        this.transport = transport;
        this.root = root;
    }

    /// <summary>
    /// Creates the static wallet for <see cref="CreateStaticWalletRequest.OrderId"/>, or returns the
    /// one it already has, so a retry is always safe. The same order id with another wallet, asset or
    /// network fails with a <see cref="FlonixoConflictException"/>.
    /// </summary>
    public Task<StaticWallet> CreateAsync(CreateStaticWalletRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.OrderId);
        return transport.PostAsync<StaticWallet>($"{root}/static-wallets", request, Transport.NewIdempotencyKey(), cancellationToken);
    }

    /// <summary>Reads a static wallet with its top-ups.</summary>
    public Task<StaticWallet> GetAsync(Guid staticWalletId, CancellationToken cancellationToken = default)
        => transport.GetAsync<StaticWallet>($"{root}/static-wallets/{staticWalletId:D}", cancellationToken);

    /// <summary>Reads the static wallet of one of your order ids, with its top-ups.</summary>
    public Task<StaticWallet> GetByOrderIdAsync(string orderId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(orderId);
        return transport.GetAsync<StaticWallet>($"{root}/static-wallets/by-order/{Uri.EscapeDataString(orderId)}", cancellationToken);
    }

    /// <summary>Lists static wallets, newest first, without their top-ups (at most 200).</summary>
    public Task<IReadOnlyList<StaticWallet>> ListAsync(int limit = 50, CancellationToken cancellationToken = default)
        => transport.GetAsync<IReadOnlyList<StaticWallet>>($"{root}/static-wallets?limit={limit}", cancellationToken);

    /// <summary>Holds new top-ups instead of crediting them. Blocking twice changes nothing.</summary>
    public Task<StaticWallet> BlockAsync(Guid staticWalletId, CancellationToken cancellationToken = default)
        => transport.PostAsync<StaticWallet>($"{root}/static-wallets/{staticWalletId:D}/block", new { }, Transport.NewIdempotencyKey(), cancellationToken);

    /// <summary>Credits new top-ups again. Top-ups held while blocked stay held.</summary>
    public Task<StaticWallet> UnblockAsync(Guid staticWalletId, CancellationToken cancellationToken = default)
        => transport.PostAsync<StaticWallet>($"{root}/static-wallets/{staticWalletId:D}/unblock", new { }, Transport.NewIdempotencyKey(), cancellationToken);
}

/// <summary>
/// Sends crypto from your wallet to an external address. Needs a key with <c>payouts:write</c> /
/// <c>payouts:read</c>. The risk rules decide each payout: a cleared one is reserved and sent, a
/// held one waits for a compliance review.
/// </summary>
public sealed class PayoutsClient
{
    private readonly Transport transport;
    private readonly string root;

    internal PayoutsClient(Transport transport, string root)
    {
        this.transport = transport;
        this.root = root;
    }

    /// <summary>
    /// Requests a payout for <see cref="CreatePayoutRequest.OrderId"/>, or returns the one it already
    /// has, so a retry never sends twice. The same order id with other terms fails with a
    /// <see cref="FlonixoConflictException"/>.
    /// </summary>
    public Task<Payout> CreateAsync(CreatePayoutRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.OrderId);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Address);
        if (request.Amount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(request), "The amount must be positive.");
        }

        return transport.PostAsync<Payout>($"{root}/payouts", request, Transport.NewIdempotencyKey(), cancellationToken);
    }

    /// <summary>Reads a payout with its history.</summary>
    public Task<Payout> GetAsync(Guid payoutId, CancellationToken cancellationToken = default)
        => transport.GetAsync<Payout>($"{root}/payouts/{payoutId:D}", cancellationToken);

    /// <summary>Reads the payout of one of your order ids, with its history.</summary>
    public Task<Payout> GetByOrderIdAsync(string orderId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(orderId);
        return transport.GetAsync<Payout>($"{root}/payouts/by-order/{Uri.EscapeDataString(orderId)}", cancellationToken);
    }

    /// <summary>Lists payouts, newest first, without their history (at most 200).</summary>
    public Task<IReadOnlyList<Payout>> ListAsync(int limit = 50, CancellationToken cancellationToken = default)
        => transport.GetAsync<IReadOnlyList<Payout>>($"{root}/payouts?limit={limit}", cancellationToken);

    /// <summary>Cancels a payout that is in review or not yet sent; its reserved funds are released.</summary>
    public Task<Payout> CancelAsync(Guid payoutId, string? note = null, CancellationToken cancellationToken = default)
        => transport.PostAsync<Payout>($"{root}/payouts/{payoutId:D}/cancel", new { note }, Transport.NewIdempotencyKey(), cancellationToken);
}

/// <summary>
/// Reads and changes auto-convert rules and lists conversions. Needs a key with
/// <c>auto-convert:write</c> / <c>auto-convert:read</c>.
/// </summary>
public sealed class AutoConvertClient
{
    private readonly Transport transport;
    private readonly string root;

    internal AutoConvertClient(Transport transport, string root)
    {
        this.transport = transport;
        this.root = root;
    }

    /// <summary>Turns auto-convert on for the wallet: payments credited from now on are sold for <paramref name="targetAsset"/>.</summary>
    public Task<AutoConvertRule> EnableAsync(Guid walletId, string targetAsset, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetAsset);
        return transport.PutAsync<AutoConvertRule>($"{root}/wallets/{walletId:D}/auto-convert", new { targetAsset }, cancellationToken);
    }

    /// <summary>Turns it off. Conversions already recorded still run.</summary>
    public Task<AutoConvertRule> DisableAsync(Guid walletId, CancellationToken cancellationToken = default)
        => transport.DeleteAsync<AutoConvertRule>($"{root}/wallets/{walletId:D}/auto-convert", cancellationToken);

    /// <summary>Reads the wallet's rule.</summary>
    public Task<AutoConvertRule> GetAsync(Guid walletId, CancellationToken cancellationToken = default)
        => transport.GetAsync<AutoConvertRule>($"{root}/wallets/{walletId:D}/auto-convert", cancellationToken);

    /// <summary>Lists conversions, newest first (at most 200).</summary>
    public Task<IReadOnlyList<AutoConversion>> ListConversionsAsync(int limit = 50, CancellationToken cancellationToken = default)
        => transport.GetAsync<IReadOnlyList<AutoConversion>>($"{root}/auto-conversions?limit={limit}", cancellationToken);
}

internal static class Idempotency
{
    public const int MaximumLength = 100;

    public static void Check(string? key)
    {
        if (key is not null && (string.IsNullOrWhiteSpace(key) || key.Length > MaximumLength))
        {
            throw new ArgumentException($"An idempotency key must be 1 to {MaximumLength} characters.", nameof(key));
        }
    }
}
