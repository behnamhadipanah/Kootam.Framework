using System.Text;
using System.Text.Json;

namespace Kootam.Payments.Flonixo.UnitTest;

public sealed class WebhookTests
{
    private static readonly JsonElement Vectors = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "webhook-signatures.json"))).RootElement;

    public static TheoryData<string> Cases()
    {
        var data = new TheoryData<string>();
        foreach (var item in Vectors.GetProperty("cases").EnumerateArray())
        {
            data.Add(item.GetProperty("name").GetString()!);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Shared_signature_vectors_verify_as_expected(string name)
    {
        var item = Vectors.GetProperty("cases").EnumerateArray().Single(entry => entry.GetProperty("name").GetString() == name);
        var body = Encoding.UTF8.GetBytes(item.GetProperty("body").GetString()!);
        var now = DateTimeOffset.FromUnixTimeSeconds(item.GetProperty("now").GetInt64());

        var valid = FlonixoWebhooks.VerifySignature(body, item.GetProperty("header").GetString(), Vectors.GetProperty("secret").GetString()!, now: now);

        Assert.Equal(item.GetProperty("valid").GetBoolean(), valid);
    }

    [Fact]
    public void A_verified_event_is_parsed_with_decimal_amounts()
    {
        var item = Vectors.GetProperty("cases")[0];
        var now = DateTimeOffset.FromUnixTimeSeconds(item.GetProperty("now").GetInt64());

        var received = FlonixoWebhooks.ConstructEvent(item.GetProperty("body").GetString()!, item.GetProperty("header").GetString(), Vectors.GetProperty("secret").GetString()!, now: now);

        Assert.Equal(WebhookEventTypes.InvoicePaid, received.Type);
        Assert.Equal(1, received.Version);
        var invoice = received.InvoiceData();
        Assert.Equal("Paid", invoice.Status);
        Assert.Equal(125.50m, invoice.Amount);
        Assert.Equal("order-1001", invoice.MerchantReference);
        Assert.Throws<InvalidOperationException>(() => received.RefundData());
    }

    [Fact]
    public void A_bad_signature_throws_before_the_body_is_parsed()
    {
        var error = Assert.Throws<FlonixoSignatureException>(() => FlonixoWebhooks.ConstructEvent("not json", "t=1,v1=00", "whsec_x"));
        Assert.Contains("signature", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Sign_produces_what_verify_accepts()
    {
        var body = Encoding.UTF8.GetBytes("""{"id":"e1","type":"webhook.test","version":1,"created_at":"2026-12-13T07:00:00Z","workspace_id":"0193b8a0-0000-7000-8000-0000000000aa","data":{}}""");
        var at = DateTimeOffset.UtcNow;

        var header = FlonixoWebhooks.Sign(body, "whsec_local", at);

        Assert.True(FlonixoWebhooks.VerifySignature(body, header, "whsec_local"));
        Assert.False(FlonixoWebhooks.VerifySignature(body, header, "whsec_local", now: at.AddMinutes(6)));
    }
}
