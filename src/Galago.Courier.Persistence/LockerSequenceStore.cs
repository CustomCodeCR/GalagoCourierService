using Galago.Courier.Application;
using Galago.Courier.Contracts;
using Galago.Courier.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Galago.Courier.Persistence;
public sealed class LockerSequenceStore(ServiceDbContext db) : ILockerSequenceStore
{
    internal static Task Lock(ServiceDbContext db, CancellationToken ct) =>
        db.Database.ExecuteSqlRawAsync("SELECT id FROM courier.locker_sequence WHERE id=1 FOR UPDATE", ct);
    internal static async Task<LockerSequenceState> ReadState(ServiceDbContext db, CancellationToken ct)
    {
        var state = await db.Database.SqlQueryRaw<LockerSequenceState>("""
            SELECT GREATEST(s.last_number, COALESCE(MAX(l."Number"),0))+1 AS "NextNumber",
                   s.automatic_enabled AS "AutomaticEnabled",
                   COALESCE(MAX(l."Number"),0) AS "HighestExistingNumber"
            FROM courier.locker_sequence s LEFT JOIN courier.miami_lockers l ON true
            WHERE s.id=1 GROUP BY s.last_number,s.automatic_enabled
            """).SingleAsync(ct);
        return state;
    }
    internal static Task Advance(ServiceDbContext db, long last, bool enabled, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"UPDATE courier.locker_sequence SET last_number=GREATEST(last_number,{last}), automatic_enabled={enabled} WHERE id=1",ct);
    private static Task Audit(ServiceDbContext db, string action, long before, long after, string actor, string reason, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO courier.locker_sequence_audit(id,action,previous_next,new_next,actor,reason,occurred_at_utc) VALUES ({Guid.NewGuid()},{action},{before},{after},{actor},{reason},{DateTimeOffset.UtcNow})",ct);
    private static string Reason(string? reason)
    {
        reason=reason?.Trim();
        if(reason is null || reason.Length is <3 or >500) throw new ArgumentException("Motivo obligatorio (3 a 500 caracteres).");
        return reason;
    }
    public Task<LockerSequenceState> Read(CancellationToken ct) => ReadState(db,ct);
    public async Task<LockerSequenceState> Configure(long next, long expected, string reason, string actor, CancellationToken ct)
    {
        reason=Reason(reason);
        if(next<1 || next>=long.MaxValue || expected<1) throw new ArgumentException("Consecutivo inválido.");
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        await Lock(db,ct);
        var state=await ReadState(db,ct);
        if(state.NextNumber!=expected || next<state.NextNumber) throw new LockerSequenceException("courier.sequence.changed_or_cannot_decrease");
        await Advance(db,next-1,true,ct);
        await Audit(db,"configure",state.NextNumber,next,actor,reason,ct);
        db.Outbox.Add(LockerEvents.SequenceInvalidation(next));
        await db.SaveChangesAsync(ct);
        var result=await ReadState(db,ct);
        await tx.CommitAsync(ct);
        return result;
    }
    private static MiamiLocker Historical(ImportLockerRow row, string actor)
    {
        if(!LockerRules.TryParseHistoricalCode(row.LockerNumber,out var code,out var number))
            throw new ArgumentException("Código histórico CF inválido.");
        var item = new MiamiLocker { Id=Guid.NewGuid(), Number=number, HistoricalCode=code, CreatedAtUtc=DateTimeOffset.UtcNow,CreatedBy=actor };
        LockerRules.Apply(item,LockerRules.WithCreateDefaults(row.Data ?? throw new ArgumentException("Datos requeridos.")));
        LockerRules.QueueHacienda(item);
        return item;
    }
    public async Task<IReadOnlyList<MiamiLocker>> Import(ImportLockersRequest request,string actor,CancellationToken ct)
    {
        var reason=Reason(request.Reason);
        if(request.Rows is null || request.Rows.Count is <1 or >500) throw new ArgumentException("Importe entre 1 y 500 registros por lote.");
        var rows=request.Rows.Select(row=>Historical(row,actor)).ToList();
        if(rows.Select(x=>x.LockerNumber).Distinct(StringComparer.Ordinal).Count()!=rows.Count)
            throw new LockerSequenceException("courier.sequence.duplicate_import");
        var result=await Persist(rows,actor,reason,false,ct);
        return result.Rows;
    }
    public async Task<HistoricalExcelResult> ImportExcel(ParsedHistoricalExcel parsed,string reason,string actor,CancellationToken ct)
    {
        reason=Reason(reason);
        var rows=parsed.Rows.Select(row=>Historical(row,actor)).ToList();
        var result=await Persist(rows,actor,reason,true,ct);
        return new HistoricalExcelResult(result.Rows.Count,result.Existing,result.Rows.Count(x=>x.HaciendaStatus=="pending"),parsed.Preview);
    }
    private async Task<(IReadOnlyList<MiamiLocker> Rows,int Existing)> Persist(List<MiamiLocker> rows,string actor,string reason,bool skipExisting,CancellationToken ct)
    {
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        await Lock(db,ct);
        var state=await ReadState(db,ct);
        if(state.AutomaticEnabled) throw new LockerSequenceException("courier.sequence.import_closed");
        var codes=rows.Select(x=>x.LockerNumber).ToArray();
        var numbers=rows.Select(x=>x.Number).Distinct().ToArray();
        var existingItems=await db.MiamiLockers.AsNoTracking()
            .Where(x=>(x.HistoricalCode!=null && codes.Contains(x.HistoricalCode)) || (x.HistoricalCode==null && numbers.Contains(x.Number)))
            .Select(x=>new {x.HistoricalCode,x.Number}).ToListAsync(ct);
        var existingCodes=existingItems.Select(x=>x.HistoricalCode??MiamiLocker.FormatNumber(x.Number)).ToHashSet(StringComparer.Ordinal);
        var existing=rows.RemoveAll(x=>existingCodes.Contains(x.LockerNumber));
        if(existing>0&&!skipExisting) throw new LockerSequenceException("courier.sequence.duplicate_import");
        if(rows.Count==0){await tx.CommitAsync(ct);return (rows,existing);}
        try
        {
            db.MiamiLockers.AddRange(rows);
            db.Outbox.AddRange(rows.Select(LockerEvents.Invalidation));
            var last=Math.Max(state.NextNumber-1,rows.Max(x=>x.Number));
            await Advance(db,last,false,ct);
            await Audit(db,"historical_import",state.NextNumber,last+1,actor,reason,ct);
            db.Outbox.Add(LockerEvents.SequenceInvalidation(last+1));
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return (rows,existing);
        }
        catch(DbUpdateException ex) when(ex.InnerException is PostgresException {SqlState:PostgresErrorCodes.UniqueViolation})
        { throw new LockerSequenceException("courier.sequence.duplicate_import"); }
    }
}
