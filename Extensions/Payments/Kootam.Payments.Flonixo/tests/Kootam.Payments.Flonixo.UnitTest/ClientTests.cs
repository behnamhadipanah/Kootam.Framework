using System.Net;
using System.Text.Json;

namespace Kootam.Payments.Flonixo.UnitTest;

public sealed class ClientTests
{
    private const string Key = "flx_abcd1234_notarealsecretjustatestvalue";
    private static readonly Guid Workspace = Guid.Parse("0193b8a0-0000-7000-8000-0000000000aa");
    private static readonly Guid Wallet = Guid.Parse("0193b8a0-0000-7000-8000-0000000000c1");

    private const string CheckoutJson = """
        {"data":{"checkoutId":"Zr9yGx0d3QeM2vK7c1nB8w","invoiceId":"0193b8a0-0000-7000-8000-0000000000b1","mode":"Hosted","state":"Paid","invoiceStatus":"Paid",
        "assetCode":"ETH","network":"Ethereum","amount":"1.50","creditedAmount":"1.50","feeTotal":"0","netCreditedAmount":"1.50",
        "depositAddress":"0x1111111111111111111111111111111111111111","depositMemo":null,"expiresAt":"2026-12-13T07:30:00+00:00","merchantReference":"order-1",
        "payments":[{"observationId":"0193b8a0-0000-7000-8000-0000000000d1","transactionHash":"0xabc","assetCode":"ETH","amount":"1.50","feeAmount":"0","netAmount":"1.50",
        "status":"Confirmed","credited":true,"review":"None","reviewReason":null,"payerAddress":"0x2222222222222222222222222222222222222222","newField":1}],
        "someFutureField":"ignored"},"success":true,"statusCode":0,"message":null}
        """;

    private static (FlonixoClient Client, FakeHandler Handler) Create(int maxRetries = 2, Action<FlonixoDeprecationNotice>? onDeprecation = null)
    {
        var handler = new FakeHandler();
        var client = new FlonixoClient(
            new FlonixoClientOptions
            {
                ApiKey = Key,
                WorkspaceId = Workspace,
                BaseAddress = new Uri("https://api.flonixo.test/"),
                MaxRetries = maxRetries,
                InitialRetryDelay = TimeSpan.FromMilliseconds(1),
                OnDeprecation = onDeprecation
            },
            new HttpClient(handler));
        return (client, handler);
    }

    private static CreateCheckoutRequest Order => new()
    {
        WalletId = Wallet,
        AssetCode = "ETH",
        Network = "Ethereum",
        Amount = 1.50m,
        MerchantReference = "order-1"
    };

    [Fact]
    public async Task Create_checkout_sends_the_key_the_idempotency_key_and_amounts_as_strings()
    {
        var (client, handler) = Create();
        handler.Respond(HttpStatusCode.OK, CheckoutJson);

        var checkout = await client.Checkouts.CreateAsync(Order, "order-1");

        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal($"https://api.flonixo.test/api/v1/business-workspaces/{Workspace:D}/checkouts", sent.Uri.ToString());
        Assert.Equal(Key, sent.Headers["X-Flonixo-Api-Key"]);
        Assert.Equal("order-1", sent.Headers["Idempotency-Key"]);
        Assert.StartsWith("flonixo-dotnet/", sent.Headers["User-Agent"], StringComparison.Ordinal);
        using var body = JsonDocument.Parse(sent.Body!);
        Assert.Equal(JsonValueKind.String, body.RootElement.GetProperty("amount").ValueKind);
        Assert.Equal("1.50", body.RootElement.GetProperty("amount").GetString());
        Assert.Equal("Hosted", body.RootElement.GetProperty("mode").GetString());

        Assert.True(checkout.IsPaid);
        Assert.Equal(1.50m, checkout.Amount);
        Assert.Equal(1.50m, Assert.Single(checkout.Payments).NetAmount);
    }

    [Fact]
    public async Task A_create_without_a_key_gets_one_and_reuses_it_on_retries()
    {
        var (client, handler) = Create();
        handler.Respond(HttpStatusCode.ServiceUnavailable)
            .Throw(new HttpRequestException("connection reset"))
            .Respond(HttpStatusCode.OK, CheckoutJson);

        await client.Checkouts.CreateAsync(Order);

        Assert.Equal(3, handler.Requests.Count);
        var keys = handler.Requests.Select(item => item.Headers["Idempotency-Key"]).Distinct().ToList();
        var key = Assert.Single(keys);
        Assert.StartsWith("sdk_", key, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Each_create_call_gets_its_own_key()
    {
        var (client, handler) = Create();
        handler.Respond(HttpStatusCode.OK, CheckoutJson).Respond(HttpStatusCode.OK, CheckoutJson);

        await client.Checkouts.CreateAsync(Order);
        await client.Checkouts.CreateAsync(Order);

        Assert.NotEqual(handler.Requests[0].Headers["Idempotency-Key"], handler.Requests[1].Headers["Idempotency-Key"]);
    }

    [Fact]
    public async Task Retry_after_is_honoured_and_reads_are_retried()
    {
        var (client, handler) = Create();
        handler.Respond(HttpStatusCode.TooManyRequests, configure: response => response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.Zero))
            .Respond(HttpStatusCode.OK, CheckoutJson);

        var checkout = await client.Checkouts.GetAsync("Zr9yGx0d3QeM2vK7c1nB8w");

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal("order-1", checkout.MerchantReference);
    }

    [Fact]
    public async Task Server_errors_surface_after_the_retries_run_out()
    {
        var (client, handler) = Create(maxRetries: 2);
        handler.Respond(HttpStatusCode.InternalServerError).Respond(HttpStatusCode.BadGateway).Respond(HttpStatusCode.ServiceUnavailable);

        var error = await Assert.ThrowsAsync<FlonixoServerException>(() => client.Checkouts.GetAsync("Zr9yGx0d3QeM2vK7c1nB8w"));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, error.StatusCode);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task Network_failures_become_a_connection_error_without_the_key()
    {
        var (client, handler) = Create(maxRetries: 1);
        handler.Throw(new HttpRequestException("refused")).Throw(new HttpRequestException("refused"));

        var error = await Assert.ThrowsAsync<FlonixoConnectionException>(() => client.Checkouts.CreateAsync(Order));

        Assert.Equal(2, handler.Requests.Count);
        Assert.DoesNotContain(Key, error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Client_errors_are_not_retried_and_are_typed()
    {
        var (client, handler) = Create();
        handler.Respond(HttpStatusCode.NotFound, """{"data":null,"success":false,"statusCode":0,"message":"The checkout was not found."}""",
            response => response.Headers.Add("X-Correlation-Id", "corr-1"));

        var error = await Assert.ThrowsAsync<FlonixoNotFoundException>(() => client.Checkouts.GetAsync("missing"));

        Assert.Single(handler.Requests);
        Assert.Equal("The checkout was not found.", error.Message);
        Assert.Null(error.Code);
        Assert.Equal("corr-1", error.CorrelationId);
    }

    [Fact]
    public async Task A_reused_idempotency_key_is_a_typed_conflict()
    {
        var (client, handler) = Create();
        handler.Respond(HttpStatusCode.Conflict, """{"data":null,"success":false,"statusCode":0,"message":"idempotency_key_reused"}""");

        var error = await Assert.ThrowsAsync<FlonixoConflictException>(() => client.Checkouts.CreateAsync(Order, "order-1"));

        Assert.True(error.IsIdempotencyKeyReused);
        Assert.Equal("idempotency_key_reused", error.Code);
    }

    [Fact]
    public async Task Validation_problems_carry_the_field_errors()
    {
        var (client, handler) = Create();
        handler.Respond(HttpStatusCode.BadRequest, """{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.1","title":"One or more validation errors occurred.","status":400,"errors":{"Amount":["The Amount field is required."]}}""");

        var error = await Assert.ThrowsAsync<FlonixoValidationException>(() => client.Checkouts.CreateAsync(Order));

        Assert.Equal("One or more validation errors occurred.", error.Message);
        Assert.Equal(["The Amount field is required."], error.Errors["Amount"]);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, typeof(FlonixoAuthenticationException))]
    [InlineData(HttpStatusCode.Forbidden, typeof(FlonixoPermissionException))]
    [InlineData(HttpStatusCode.Gone, typeof(FlonixoGoneException))]
    [InlineData(HttpStatusCode.UnprocessableEntity, typeof(FlonixoValidationException))]
    [InlineData(HttpStatusCode.MethodNotAllowed, typeof(FlonixoApiException))]
    public async Task Statuses_map_to_exception_types(HttpStatusCode status, Type expected)
    {
        var (client, handler) = Create();
        handler.Respond(status);

        var error = await Assert.ThrowsAnyAsync<FlonixoApiException>(() => client.Refunds.GetAsync(Guid.NewGuid()));

        Assert.IsType(expected, error);
        Assert.Equal(status, error.StatusCode);
        Assert.DoesNotContain(Key, error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refund_requests_send_null_for_a_full_refund_and_parse_history()
    {
        var (client, handler) = Create();
        var invoice = Guid.NewGuid();
        var observation = Guid.NewGuid();
        handler.Respond(HttpStatusCode.OK, $$"""
            {"data":{"refundId":"{{Guid.NewGuid()}}","invoiceId":"{{invoice}}","observationId":"{{observation}}","assetCode":"ETH","network":"Ethereum","amount":"1.5",
            "full":true,"destinationKind":"Original","destinationAddress":"0x2222222222222222222222222222222222222222","status":"InReview","reviewReason":"compliance_review",
            "reviewCode":null,"merchantNote":null,"requestedBy":"{{Guid.NewGuid()}}","requestedAt":"2026-12-13T07:00:00+00:00","approvedBy":null,"approvedAt":null,
            "confirmationExpiresAt":null,"destinationConfirmationToken":null,
            "history":[{"fromStatus":null,"toStatus":"Requested","reason":"requested_full","actorId":null,"note":null,"at":"2026-12-13T07:00:00+00:00"}],
            "networkFee":"0.01","networkFeePaidBy":"Payer","payerReceives":"1.49"},"success":true}
            """);

        var refund = await client.Refunds.CreateAsync(new CreateRefundRequest { InvoiceId = invoice, ObservationId = observation }, "return-77");

        var sent = Assert.Single(handler.Requests);
        Assert.Equal("return-77", sent.Headers["Idempotency-Key"]);
        using var body = JsonDocument.Parse(sent.Body!);
        Assert.False(body.RootElement.TryGetProperty("amount", out _));
        Assert.Equal("Original", body.RootElement.GetProperty("destination").GetString());
        Assert.Equal("Merchant", body.RootElement.GetProperty("networkFee").GetString());
        Assert.Equal("InReview", refund.Status);
        Assert.Equal((0.01m, "Payer", 1.49m), (refund.NetworkFee, refund.NetworkFeePaidBy, refund.PayerReceives));
        Assert.Equal(1.5m, refund.Amount);
        Assert.Equal("requested_full", Assert.Single(refund.History).Reason);
    }

    [Fact]
    public async Task A_numeric_amount_in_a_response_is_refused()
    {
        var (client, handler) = Create();
        handler.Respond(HttpStatusCode.OK, CheckoutJson.Replace("\"amount\":\"1.50\",\"creditedAmount\"", "\"amount\":1.5,\"creditedAmount\"", StringComparison.Ordinal));

        await Assert.ThrowsAsync<FlonixoException>(() => client.Checkouts.GetAsync("Zr9yGx0d3QeM2vK7c1nB8w"));
    }

    [Fact]
    public async Task Deprecation_headers_are_reported()
    {
        FlonixoDeprecationNotice? notice = null;
        var (client, handler) = Create(onDeprecation: item => notice = item);
        handler.Respond(HttpStatusCode.OK, CheckoutJson, response =>
        {
            response.Headers.TryAddWithoutValidation("Deprecation", "@1797145200");
            response.Headers.TryAddWithoutValidation("Sunset", "Sat, 12 Jun 2027 00:00:00 GMT");
            response.Headers.TryAddWithoutValidation("Link", "<https://docs.flonixo.test/deprecations/v1-checkouts>; rel=\"deprecation\"");
        });

        await client.Checkouts.GetAsync("Zr9yGx0d3QeM2vK7c1nB8w");

        Assert.NotNull(notice);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1797145200), notice.DeprecatedAt);
        Assert.Equal(new DateTimeOffset(2027, 6, 12, 0, 0, 0, TimeSpan.Zero), notice.Sunset);
        Assert.Equal("https://docs.flonixo.test/deprecations/v1-checkouts", notice.Link);
    }

    [Fact]
    public async Task Bad_input_is_refused_before_any_request()
    {
        var (client, handler) = Create();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.Checkouts.CreateAsync(Order with { Amount = 0m }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.Checkouts.CreateAsync(Order, new string('k', 101)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.Refunds.CreateAsync(new CreateRefundRequest { InvoiceId = Guid.NewGuid(), ObservationId = Guid.NewGuid(), Amount = -1m }));
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData("sk_live_123", "https://api.flonixo.test/")]
    [InlineData(Key, "http://api.flonixo.test/")]
    public void Options_are_checked(string key, string baseAddress)
        => Assert.ThrowsAny<ArgumentException>(() => new FlonixoClient(new FlonixoClientOptions { ApiKey = key, WorkspaceId = Workspace, BaseAddress = new Uri(baseAddress) }));

    [Fact]
    public void Plain_http_is_allowed_for_localhost()
    {
        using var client = new FlonixoClient(new FlonixoClientOptions { ApiKey = Key, WorkspaceId = Workspace, BaseAddress = new Uri("http://localhost:5000/") });
        Assert.NotNull(client.Checkouts);
    }
}
