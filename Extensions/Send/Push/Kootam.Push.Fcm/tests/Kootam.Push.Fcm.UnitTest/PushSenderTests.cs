using System.Net.Http;
using Kootam.Push.Fcm;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Kootam.Push.Fcm.UnitTest;

public class PushSenderTests
{
    [Fact]
    public async Task Invalid_token_response_removes_the_token()
    {
        var store = new InMemoryDeviceTokenStore();
        await store.RegisterAsync("user", "phone", "dead-token");
        var handler = new ScriptedHandler(System.Net.HttpStatusCode.NotFound, """{"error":{"status":"NOT_FOUND","message":"UNREGISTERED"}}""");
        var sender = new FcmPushSender(
            new SingleClientFactory(handler),
            new StaticToken(),
            store,
            Options.Create(new FcmOptions { Mode = "Fcm", ProjectId = "demo" }),
            NullLogger<FcmPushSender>.Instance);

        await sender.SendAsync(new PushMessage("dead-token", "Hello", "World"));

        Assert.Null(await store.GetAsync("user", "phone"));
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task Log_mode_does_not_call_the_http_handler()
    {
        var handler = new ScriptedHandler(System.Net.HttpStatusCode.OK, "{}");
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Fcm:Mode"] = "Log" });
        builder.Services.AddKootamPush(builder.Configuration);
        builder.Services.AddSingleton<IHttpClientFactory>(new SingleClientFactory(handler));
        using var host = builder.Build();

        await host.Services.GetRequiredService<IPushSender>().SendAsync(new PushMessage("token", "Title", "Body"));

        Assert.Equal(0, handler.Calls);
    }

    private sealed class StaticToken : IFcmAccessTokenProvider
    {
        public Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default) => Task.FromResult("access");
    }

    private sealed class SingleClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class ScriptedHandler(System.Net.HttpStatusCode status, string body) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body)
            });
        }
    }
}
