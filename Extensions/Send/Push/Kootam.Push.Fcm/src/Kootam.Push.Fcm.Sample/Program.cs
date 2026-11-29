using Kootam.Push;
using Kootam.Push.Fcm;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);
builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
{
    ["Fcm:Mode"] = "Log"
});
builder.Services.AddKootamPush(builder.Configuration);

using var host = builder.Build();
var store = host.Services.GetRequiredService<IDeviceTokenStore>();
await store.RegisterAsync("user-1", "phone", "sample-token");

var sender = host.Services.GetRequiredService<IPushSender>();
await sender.SendAsync(new PushMessage("sample-token", "Listing published", "A new listing is live."));
Console.WriteLine("Logged push sent.");
