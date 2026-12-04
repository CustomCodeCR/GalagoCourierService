using CustomCodeFramework.Redis.DependencyInjection;
using CustomCodeFramework.Redis.Streams.DependencyInjection;
using Galago.Courier.Persistence;
using Galago.Courier.Workers;
using Microsoft.EntityFrameworkCore;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddDbContext<ServiceDbContext>(o => o.UseNpgsql(builder.Configuration["Postgres:ConnectionString"] ?? throw new InvalidOperationException("Postgres connection required.")));
builder.Services.AddCustomCodeRedis(builder.Configuration);
builder.Services.AddCustomCodeRedisStreams(builder.Configuration);
builder.Services.AddHostedService<OutboxWorker>();
await builder.Build().RunAsync();
