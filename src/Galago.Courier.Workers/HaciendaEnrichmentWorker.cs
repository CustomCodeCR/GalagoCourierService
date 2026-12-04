using System.Net;
using System.Text.Json;
using Galago.Courier.Application;
using Galago.Courier.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Galago.Courier.Workers;

// Durable queue stored on the historical locker; processing survives worker restarts.
// Only the official lookup name changes, never the historical CF or contact details.
public sealed class HaciendaEnrichmentWorker(IServiceScopeFactory scopes, ILogger<HaciendaEnrichmentWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while(!stoppingToken.IsCancellationRequested)
        {
            TimeSpan delay;
            try { delay=await ProcessOne(stoppingToken); }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
            catch(DbUpdateConcurrencyException){delay=TimeSpan.FromSeconds(1);}
            catch(Exception ex){logger.LogWarning("Historical Hacienda processing failed: {ErrorType}",ex.GetType().Name);delay=TimeSpan.FromSeconds(30);}
            await Task.Delay(delay,stoppingToken);
        }
    }
    private async Task<TimeSpan> ProcessOne(CancellationToken ct)
    {
        using var scope=scopes.CreateScope();
        var db=scope.ServiceProvider.GetRequiredService<ServiceDbContext>();
        var lookup=scope.ServiceProvider.GetRequiredService<IHaciendaLookup>();
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        // Serialize lookups across worker replicas; don't lock the locker row while calling Hacienda.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(697324602)",ct);
        var now=DateTimeOffset.UtcNow;
        var item=await db.MiamiLockers.Where(x=>x.IsActive&&x.HaciendaStatus=="pending"&&x.HaciendaNextAttemptAtUtc<=now)
            .OrderBy(x=>x.HaciendaNextAttemptAtUtc).ThenBy(x=>x.Number).FirstOrDefaultAsync(ct);
        if(item is null){await tx.CommitAsync(ct);return TimeSpan.FromSeconds(10);}
        var delay=TimeSpan.FromSeconds(1);
        try
        {
            if(!LockerRules.TryNormalizeIdentification(item.Identification,out var id))item.HaciendaStatus="invalid";
            else if(await lookup.Lookup(id,ct) is { } taxpayer)
            { item.Name=LockerRules.NormalizeName(taxpayer.Name);item.HaciendaStatus="resolved"; }
            else item.HaciendaStatus="notFound";
            item.HaciendaNextAttemptAtUtc=null;
        }
        catch(Exception ex) when(!ct.IsCancellationRequested && (ex is HttpRequestException or OperationCanceledException or JsonException or ArgumentException))
        {
            item.HaciendaAttempts++;
            item.HaciendaStatus=item.HaciendaAttempts>=5?"failed":"pending";
            item.HaciendaNextAttemptAtUtc=item.HaciendaStatus=="pending"?DateTimeOffset.UtcNow.AddSeconds(Math.Min(3600,30*Math.Pow(2,item.HaciendaAttempts))):null;
            if(ex is HttpRequestException {StatusCode:HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable})delay=TimeSpan.FromSeconds(60);
            logger.LogWarning("Historical Hacienda lookup attempt {Attempt} failed: {ErrorType}",item.HaciendaAttempts,ex.GetType().Name);
        }
        item.Revision++;
        item.UpdatedAtUtc=DateTimeOffset.UtcNow;
        item.UpdatedBy="hacienda-import-worker";
        db.Outbox.Add(LockerEvents.Invalidation(item));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return delay;
    }
}
