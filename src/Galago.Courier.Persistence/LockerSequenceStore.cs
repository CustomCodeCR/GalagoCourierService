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
    public async Task<IReadOnlyList<MiamiLocker>> Import(ImportLockersRequest request,string actor,CancellationToken ct)
    {
        var reason=Reason(request.Reason);
        if(request.Rows is null || request.Rows.Count is <1 or >500) throw new ArgumentException("Importe entre 1 y 500 registros por lote.");
        var rows=new List<MiamiLocker>();
        foreach(var row in request.Rows)
        {
            var code=row.LockerNumber?.Trim();
            if(code is null || !code.StartsWith("CF",StringComparison.OrdinalIgnoreCase) ||
                !long.TryParse(code[2..],System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out var number) ||
                number<1 || number>=long.MaxValue || !string.Equals(code,MiamiLocker.FormatNumber(number),StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Código histórico CF inválido.");
            var item=new MiamiLocker { Id=Guid.NewGuid(), Number=number, CreatedAtUtc=DateTimeOffset.UtcNow,CreatedBy=actor };
            LockerRules.Apply(item,row.Data ?? throw new ArgumentException("Datos requeridos."));
            rows.Add(item);
        }
        if(rows.Select(x=>x.Number).Distinct().Count()!=rows.Count || rows.Select(x=>x.Identification).Distinct().Count()!=rows.Count)
            throw new LockerSequenceException("courier.sequence.duplicate_import");
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        await Lock(db,ct);
        var state=await ReadState(db,ct);
        if(state.AutomaticEnabled) throw new LockerSequenceException("courier.sequence.import_closed");
        try
        {
            db.MiamiLockers.AddRange(rows);
            db.Outbox.AddRange(rows.Select(LockerEvents.Invalidation));
            await db.SaveChangesAsync(ct);
            var last=Math.Max(state.NextNumber-1,rows.Max(x=>x.Number));
            await Advance(db,last,false,ct);
            await Audit(db,"historical_import",state.NextNumber,last+1,actor,reason,ct);
            db.Outbox.Add(LockerEvents.SequenceInvalidation(last+1));
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return rows;
        }
        catch(DbUpdateException ex) when(ex.InnerException is PostgresException {SqlState:PostgresErrorCodes.UniqueViolation})
        { throw new LockerSequenceException("courier.sequence.duplicate_import"); }
    }
}
