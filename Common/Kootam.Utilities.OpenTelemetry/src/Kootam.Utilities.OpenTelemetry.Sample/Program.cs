using Kootam.Utilities.OpenTelemetryRegistration;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddKootamOpenTelemetry(builder.Configuration);

var app = builder.Build();
app.MapGet("/", () => "ok");
app.Run();
