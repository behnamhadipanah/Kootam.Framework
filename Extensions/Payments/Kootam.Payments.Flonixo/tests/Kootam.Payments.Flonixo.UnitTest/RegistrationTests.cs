using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Kootam.Payments.Flonixo.UnitTest;

public sealed class RegistrationTests
{
    private const string Secret = "whsec_registration_test";

    private static ServiceProvider Build(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new ServiceCollection().AddKootamFlonixo(configuration).BuildServiceProvider();
    }

    private static Dictionary<string, string?> Valid() => new()
    {
        ["Flonixo:ApiKey"] = "flx_test_key",
        ["Flonixo:WorkspaceId"] = "6f1c1c1e-1111-4a4a-9b9b-000000000001",
        ["Flonixo:BaseUrl"] = "https://sandbox.example.test/",
        ["Flonixo:WebhookSecret"] = Secret
    };

    [Fact]
    public void Client_is_a_singleton_built_from_the_Flonixo_section()
    {
        using var provider = Build(Valid());

        var first = provider.GetRequiredService<FlonixoClient>();

        Assert.Same(first, provider.GetRequiredService<FlonixoClient>());
        Assert.NotNull(first.Checkouts);
    }

    [Fact]
    public void Missing_base_url_fails_when_the_client_is_resolved()
    {
        var settings = Valid();
        settings.Remove("Flonixo:BaseUrl");
        using var provider = Build(settings);

        Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<FlonixoClient>());
    }

    [Fact]
    public void Key_that_is_not_a_Flonixo_key_is_refused()
    {
        var settings = Valid();
        settings["Flonixo:ApiKey"] = "not-a-key";
        using var provider = Build(settings);

        Assert.Throws<ArgumentException>(() => provider.GetRequiredService<FlonixoClient>());
    }

    [Fact]
    public async Task Webhook_receiver_accepts_a_body_signed_with_the_configured_secret()
    {
        using var provider = Build(Valid());
        var receiver = provider.GetRequiredService<FlonixoWebhookReceiver>();
        var body = Encoding.UTF8.GetBytes("""{"id":"evt_1","type":"webhook.test","version":1,"created_at":"2026-12-13T07:00:00Z","workspace_id":"0193b8a0-0000-7000-8000-0000000000aa","data":{}}""");
        var header = FlonixoWebhooks.Sign(body, Secret, DateTimeOffset.UtcNow);

        var received = await receiver.ReceiveAsync(new MemoryStream(body), header, TestContext.Current.CancellationToken);

        Assert.Equal("evt_1", received.Id);
    }

    [Fact]
    public void Webhook_receiver_refuses_a_wrong_signature()
    {
        using var provider = Build(Valid());
        var receiver = provider.GetRequiredService<FlonixoWebhookReceiver>();
        var body = Encoding.UTF8.GetBytes("""{"id":"evt_1","type":"webhook.test","version":1,"created_at":"2026-12-13T07:00:00Z","workspace_id":"0193b8a0-0000-7000-8000-0000000000aa","data":{}}""");
        var header = FlonixoWebhooks.Sign(body, "whsec_other", DateTimeOffset.UtcNow);

        Assert.Throws<FlonixoSignatureException>(() => receiver.Receive(body, header));
    }

    [Fact]
    public void Webhook_receiver_without_a_secret_fails_clearly()
    {
        var settings = Valid();
        settings.Remove("Flonixo:WebhookSecret");
        using var provider = Build(settings);
        var receiver = provider.GetRequiredService<FlonixoWebhookReceiver>();

        Assert.Throws<InvalidOperationException>(() => receiver.Receive("{}"u8, "t=1,v1=00"));
    }
}
