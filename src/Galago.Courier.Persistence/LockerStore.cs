using Galago.Courier.Application;
using Galago.Courier.Contracts;
using Galago.Courier.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Galago.Courier.Persistence;
public sealed class LockerStore(ServiceDbContext db) : ILockerStore
{
    public Task<MiamiLocker?> Get(Guid id, CancellationToken ct) => db.MiamiLockers.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.IsActive, ct);
    public Task<bool> Exists(Guid id, CancellationToken ct) => db.MiamiLockers.AsNoTracking().AnyAsync(x => x.Id == id, ct);
    public async Task<LockerPage> List(int page, int size, string? search, CancellationToken ct)
    {
        page = Math.Clamp(page, 1, 1000000); size = Math.Clamp(size, 1, 100);
        var q = db.MiamiLockers.AsNoTracking().Where(x => x.IsActive);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            var number = term.StartsWith("cf", StringComparison.Ordinal) && long.TryParse(term[2..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : -1;
            var code = term.ToUpperInvariant();
            var canonicalNumber = number >= 0 && code == MiamiLocker.FormatNumber(number) ? number : -1;
            q = q.Where(x => x.Name.ToLower().Contains(term) || x.Identification.Contains(term) || x.Email.ToLower().Contains(term) || x.HistoricalCode == code || (x.HistoricalCode == null && x.Number == canonicalNumber) || (x.SjoAccountNumber != null && x.SjoAccountNumber.ToLower().Contains(term)));
        }
        return new LockerPage(page, size, await q.CountAsync(ct), await q.OrderByDescending(x => x.Number).ThenBy(x => x.HistoricalCode).Skip((page-1)*size).Take(size).ToListAsync(ct));
    }
    public async Task<MiamiLocker> Create(MiamiLocker item, Func<MiamiLocker, OutboxEvent[]> events, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            await LockerSequenceStore.Lock(db, ct);
            var state = await LockerSequenceStore.ReadState(db, ct);
            if (!state.AutomaticEnabled) throw new LockerSequenceException("courier.sequence.not_enabled");
            if (state.NextNumber >= long.MaxValue) throw new LockerSequenceException("courier.sequence.exhausted");
            if (!string.IsNullOrEmpty(item.Identification) && await db.MiamiLockers.AnyAsync(x=>x.Identification==item.Identification,ct))
                throw new LockerConflictException();
            item.Number = state.NextNumber;
            await LockerSequenceStore.Advance(db, item.Number, true, ct);
            db.MiamiLockers.Add(item);
            await db.SaveChangesAsync(ct);
            db.Outbox.AddRange(events(item));
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return item;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        { throw new LockerConflictException(); }
    }
    public async Task<bool> Update(MiamiLocker item, long expectedRevision, OutboxEvent[] events, CancellationToken ct)
    {
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        await LockerSequenceStore.Lock(db,ct);
        if(item.HistoricalCode is null && !string.IsNullOrEmpty(item.Identification))
        {
            var original=await db.MiamiLockers.AsNoTracking().Where(x=>x.Id==item.Id).Select(x=>x.Identification).SingleOrDefaultAsync(ct);
            if(original!=item.Identification && await db.MiamiLockers.AnyAsync(x=>x.Id!=item.Id && x.Identification==item.Identification,ct))
                throw new LockerConflictException();
        }
        db.Attach(item);
        var entry = db.Entry(item);
        entry.State = EntityState.Modified;
        entry.Property(x => x.Number).IsModified = false;
        entry.Property(x => x.HistoricalCode).IsModified = false;
        entry.Property(x => x.CreatedAtUtc).IsModified = false;
        entry.Property(x => x.CreatedBy).IsModified = false;
        entry.Property(x => x.Revision).OriginalValue = expectedRevision;
        db.Outbox.AddRange(events);
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return true; }
        catch (DbUpdateConcurrencyException) { return false; }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }) { throw new LockerConflictException(); }
    }
    public async Task<bool> Enqueue(OutboxEvent item, CancellationToken ct)
    {
        db.Outbox.Add(item);
        try { await db.SaveChangesAsync(ct); return true; }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }) { return false; }
    }
}
