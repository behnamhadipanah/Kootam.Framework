# Flonixo payments

`Kootam.Payments.Flonixo` is the client for the Flonixo merchant API (v1): checkouts, refunds, static wallets, payouts, auto-convert and signed webhooks. It is the Flonixo .NET SDK (`Flonixo.Sdk` in the Flonixo Api repository, `sdk/dotnet`) packaged as a Kootam extension, under the namespace `Kootam.Payments.Flonixo`, plus Kootam-style DI registration.

Use it **on the server only**. The API key (`flx_...`) must never reach a browser or a mobile app.

## Configuration

```json
{
  "Flonixo": {
    "BaseUrl": "https://<sandbox or live API>/",
    "WorkspaceId": "<business workspace id>",
    "ApiKey": "",
    "WebhookSecret": "",
    "MaxRetries": 2,
    "Timeout": "00:00:30"
  }
}
```

Keep `ApiKey` and `WebhookSecret` in user secrets, environment variables (`Flonixo__ApiKey`) or a secret store. The sandbox is a separate deployment with its own keys.

## Registration

```csharp
services.AddKootamFlonixo(configuration);           // binds the "Flonixo" section
// or
services.AddKootamFlonixo(o => { o.BaseUrl = "..."; o.WorkspaceId = id; o.ApiKey = key; });
```

This registers:

| Service | Lifetime | Notes |
|---------|----------|-------|
| `FlonixoClient` | Singleton | Uses the named `HttpClient` `"flonixo"`. Settings are validated when it is first resolved. API deprecation notices are logged as warnings. |
| `FlonixoWebhookReceiver` | Singleton | Verifies `Flonixo-Signature` with `WebhookSecret`, then parses the event. |
| `IOptions<FlonixoOptions>` | — | |

## Use

```csharp
var checkout = await flonixo.Checkouts.CreateAsync(
    new CreateCheckoutRequest { WalletId = walletId, AssetCode = "USDT", Network = "Tron", Amount = 25m, MerchantReference = orderId },
    idempotencyKey: $"order-{orderId}");

var current = await flonixo.Checkouts.GetAsync(checkout.CheckoutId);
if (current.IsPaid) { /* fulfil the order */ }
```

Also available: `flonixo.Refunds`, `flonixo.StaticWallets`, `flonixo.Payouts`, `flonixo.AutoConvert`.

Webhooks (pass the raw body, before anything parses it):

```csharp
app.MapPost("/webhooks/flonixo", async (HttpRequest request, FlonixoWebhookReceiver receiver, CancellationToken ct) =>
{
    try
    {
        var received = await receiver.ReceiveAsync(request.Body, request.Headers[FlonixoWebhooks.SignatureHeader], ct);
        if (received.Type == WebhookEventTypes.InvoicePaid) { var invoice = received.InvoiceData(); /* ... */ }
        return Results.Ok();
    }
    catch (FlonixoSignatureException)
    {
        return Results.BadRequest();
    }
});
```

Events can repeat and arrive out of order: drop an event id you already handled.

Never treat an order as paid because of a browser redirect or a query string. Only a checkout read from the API, or a webhook whose signature checks out, proves a payment.

Errors are typed (`FlonixoValidationException`, `FlonixoAuthenticationException`, `FlonixoPermissionException`, `FlonixoNotFoundException`, `FlonixoConflictException`, `FlonixoGoneException`, `FlonixoRateLimitException`, `FlonixoServerException`, `FlonixoConnectionException`, `FlonixoSignatureException`). Reads and keyed creates are retried with backoff.

## Keeping in sync with the Flonixo API

The client code is a copy of `sdk/dotnet/src/Flonixo.Sdk` in the Flonixo Api repository, with the namespace changed. When the API gains endpoints or event types, copy the SDK files again (and `sdk/test-vectors/webhook-signatures.json` into the unit test project), replace `Flonixo.Sdk` with `Kootam.Payments.Flonixo`, and run the unit tests.

Sample: `Extensions/Payments/Kootam.Payments.Flonixo/src/Kootam.Payments.Flonixo.Sample`.
