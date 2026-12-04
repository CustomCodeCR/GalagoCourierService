using System.Text.Json;
using CustomCodeFramework.Redis.Streams.Abstractions;
using CustomCodeFramework.Redis.Streams.Messages;
using Galago.Courier.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Galago.Courier.Workers;
public sealed class OutboxWorker(IServiceScopeFactory scopes, ILogger<OutboxWorker> logger, IConfiguration config, OutboxWorkerHealth health) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { health.Record(await Publish(stoppingToken), DateTimeOffset.UtcNow); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception e) { health.Record(false, DateTimeOffset.UtcNow); logger.LogError("Outbox batch failed: {ErrorType}", e.GetType().Name); }
            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        }
    }
    private async Task<bool> Publish(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ServiceDbContext>();
        var publisher = scope.ServiceProvider.GetRequiredService<IRedisStreamPublisher>();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Serialize publishers across instances. Stable event IDs make a publish/commit interruption safe to retry.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(697324601)", ct);
        var now = DateTimeOffset.UtcNow;
        var rows = await db.Outbox.Where(x => x.PublishedAtUtc == null && x.Attempts < 5 && x.NextAttemptAtUtc <= now)
            .OrderBy(x => x.CreatedAtUtc).Take(20).ToListAsync(ct);
        var successful = true;
        foreach (var item in rows)
        {
            try
            {
                var stream = item.EventType == "notifications.notification.requested"
                    ? config["Redis:Streams:Destinations:notifications.notification.requested"] ?? "dhole.notifications.events"
                    : config["Redis:Streams:Destinations:courier.miami-locker.changed.v1"] ?? "dhole.courier.realtime.v1";
                await publisher.PublishAsync(new RedisStreamMessage { StreamName=stream, MessageType=item.EventType,
                    Payload=JsonSerializer.Deserialize<JsonElement>(item.PayloadJson),
                    Headers=new Dictionary<string,string> { ["event_id"]=item.Id.ToString("D"), ["event_type"]=item.EventType, ["event_name"]=item.EventType,
                        ["source_service"]="GalagoCourierService", ["created_at_utc"]=item.CreatedAtUtc.ToString("O"), ["correlation_id"]=item.Id.ToString("D") } }, ct);
                item.PublishedAtUtc=DateTimeOffset.UtcNow; item.LastError=null;
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                successful = false;
                item.Attempts++;
                item.LastError=e.GetType().Name;
                item.NextAttemptAtUtc=DateTimeOffset.UtcNow.AddSeconds(Math.Pow(2,item.Attempts)*10);
                logger.LogWarning("Outbox event {Id} attempt {Attempt} failed", item.Id, item.Attempts);
            }
        }
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return successful;
    }
}
