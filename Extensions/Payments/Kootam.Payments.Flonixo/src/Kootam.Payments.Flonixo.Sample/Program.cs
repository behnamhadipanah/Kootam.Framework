// Minimal merchant server on Kootam.Payments.Flonixo.
// Put the key and webhook secret in user secrets or environment variables (Flonixo__ApiKey,
// Flonixo__WebhookSecret), never in appsettings.json.
//
// An order counts as paid only on what the platform says: a checkout this server read from the
// API, or a webhook whose signature checks out. A browser redirect proves nothing.
using Kootam.Payments.Flonixo;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddKootamFlonixo(builder.Configuration);

var app = builder.Build();
var walletId = app.Configuration.GetValue<Guid>("Sample:WalletId");

// Start a payment. The order id is the idempotency key, so a retry returns the same checkout.
app.MapPost("/orders/{orderId}/pay", async (string orderId, decimal amount, FlonixoClient flonixo, CancellationToken cancellationToken) =>
{
    try
    {
        var checkout = await flonixo.Checkouts.CreateAsync(
            new CreateCheckoutRequest { WalletId = walletId, AssetCode = "USDT", Network = "Tron", Amount = amount, MerchantReference = orderId },
            idempotencyKey: $"order-{orderId}",
            cancellationToken);
        return Results.Ok(new { checkout.CheckoutId, checkout.DepositAddress, checkout.Amount, checkout.ExpiresAt });
    }
    catch (FlonixoConflictException conflict) when (conflict.IsIdempotencyKeyReused)
    {
        return Results.Conflict("This order already has a checkout with a different amount.");
    }
});

// Ask the platform, whatever the browser says.
app.MapGet("/checkouts/{checkoutId}", async (string checkoutId, FlonixoClient flonixo, CancellationToken cancellationToken) =>
{
    var checkout = await flonixo.Checkouts.GetAsync(checkoutId, cancellationToken);
    return Results.Ok(new { checkout.State, paid = checkout.IsPaid });
});

// Webhooks: verify the raw body first, then act. Events can repeat; drop ids you already handled.
app.MapPost("/webhooks/flonixo", async (HttpRequest request, FlonixoWebhookReceiver receiver, CancellationToken cancellationToken) =>
{
    try
    {
        var received = await receiver.ReceiveAsync(request.Body, request.Headers[FlonixoWebhooks.SignatureHeader], cancellationToken);
        if (received.Type == WebhookEventTypes.InvoicePaid)
        {
            var invoice = received.InvoiceData();
            app.Logger.LogInformation("Invoice {InvoiceId} paid", invoice.InvoiceId);
        }

        return Results.Ok();
    }
    catch (FlonixoSignatureException)
    {
        return Results.BadRequest();
    }
});

app.Run();
