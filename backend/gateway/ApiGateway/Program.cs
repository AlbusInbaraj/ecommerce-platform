using BuildingBlocks.Web;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// Routes and destinations come from configuration ("ReverseProxy" section), so Compose and k3d differ only in addresses.
builder.Services.AddReverseProxy().LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var app = builder.Build();

app.UseServiceDefaults();

// Every request gets a correlation id (kept if the client sent one) that flows to the services and back to the client.
app.Use(async (context, next) =>
{
    const string header = "X-Correlation-Id";
    if (!context.Request.Headers.TryGetValue(header, out var correlationId) || string.IsNullOrWhiteSpace(correlationId))
    {
        correlationId = Guid.NewGuid().ToString();
        context.Request.Headers[header] = correlationId;
    }

    context.Response.Headers[header] = correlationId;
    await next();
});

// Only configured public routes are forwarded; /internal/**, /health/** of services are therefore unreachable via the gateway.
app.MapReverseProxy();

await app.RunAsync();
