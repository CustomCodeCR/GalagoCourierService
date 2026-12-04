using CustomCodeFramework.Redis.DependencyInjection;
using CustomCodeFramework.Redis.Streams.DependencyInjection;
using Galago.Courier.Persistence;
using Galago.Courier.Application;
using Galago.Courier.Infrastructure;
using Galago.Courier.Workers;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<ServiceDbContext>(o => o.UseNpgsql(builder.Configuration["Postgres:ConnectionString"] ?? throw new InvalidOperationException("Postgres connection required.")));
builder.Services.AddCustomCodeRedis(builder.Configuration);
builder.Services.AddCustomCodeRedisStreams(builder.Configuration);
builder.WebHost.UseUrls("http://+:8081");
builder.Services.AddSingleton<OutboxWorkerHealth>();
builder.Services.AddHostedService<OutboxWorker>();
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient<IHaciendaLookup,HaciendaLookup>(c=>c.Timeout=TimeSpan.FromSeconds(9));
builder.Services.AddHostedService<HaciendaEnrichmentWorker>();
var app = builder.Build();
app.MapGet("/health", (OutboxWorkerHealth health) =>
{
    var ready = health.IsReady(DateTimeOffset.UtcNow);
    return Results.Json(new
    {
        service = "GalagoCourierWorkers",
        status = ready ? "Ready" : "Unavailable",
        version = typeof(OutboxWorker).Assembly.GetName().Version?.ToString(3)
    }, statusCode: ready ? 200 : 503);
});
await app.RunAsync();
