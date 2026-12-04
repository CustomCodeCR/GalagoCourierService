using Galago.Courier.Application;
using Galago.Courier.Contracts;
using Galago.Courier.Domain;
using Galago.Courier.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
namespace Galago.Courier.IntegrationTests;
[TestClass] public class SchemaTests
{
    [TestMethod] public async Task ImportsConfiguresAndAllocatesUniqueNumbers()
    {
        var cs=Environment.GetEnvironmentVariable("COURIER_TEST_POSTGRES");
        if(string.IsNullOrWhiteSpace(cs)) { Assert.Inconclusive("Dedicated test PostgreSQL required."); return; }
        var options=new DbContextOptionsBuilder<ServiceDbContext>().UseNpgsql(cs).Options;
        await using var db=new ServiceDbContext(options);
        await db.Database.MigrateAsync();
        var store=new LockerStore(db); var sequence=new LockerSequenceStore(db);
        var before=await sequence.Read(default);
        Assert.IsFalse(before.AutomaticEnabled); Assert.AreEqual(1L,before.NextNumber);
        try { await store.Create(new MiamiLocker(),_=>[],default); Assert.Fail("Automatic creation must be blocked."); }
        catch(LockerSequenceException e) { Assert.AreEqual("courier.sequence.not_enabled",e.Code); }
        LockerRequest Data(string id)=>new(id,"Executive","Client","test@example.invalid","555","Street","Suite","555","33182");
        var imported=await sequence.Import(new([new("CF10846",Data("123456781") with { SjoAccountNumber = "sjo609340" }),new("CF10847",Data("123456782"))],"Migration"),"admin",default);
        Assert.AreEqual(2,imported.Count);
        var sjoPage = await store.List(1,25,"sjo609340",default);
        Assert.AreEqual(1,sjoPage.Total);
        Assert.AreEqual("SJO609340",((List<MiamiLocker>)sjoPage.Items).Single().SjoAccountNumber);
        Assert.AreEqual("CF10846",((List<MiamiLocker>)sjoPage.Items).Single().LockerNumber);
        Assert.AreEqual(0,await db.Outbox.CountAsync(x=>x.EventType=="notifications.notification.requested"));
        var state=await sequence.Read(default); Assert.AreEqual(10848L,state.NextNumber); Assert.IsFalse(state.AutomaticEnabled);
        try { await sequence.Import(new([new("CF10847",Data("123456784")),new("CF10849",Data("123456785"))],"Duplicate"),"admin",default); Assert.Fail("Duplicate must roll back."); }
        catch(LockerSequenceException e) { Assert.AreEqual("courier.sequence.duplicate_import",e.Code); }
        db.ChangeTracker.Clear();
        Assert.AreEqual(2,await db.MiamiLockers.CountAsync());
        var padded=await sequence.Import(new([new("CF010846",Data("") with { Name="José Peña", Email="", Phone="" }),new("CF00042",Data("")),new("CF00043",Data("123456781"))],"Preserve historical codes"),"admin",default);
        Assert.AreEqual(3,padded.Count);
        Assert.AreEqual("CF010846",padded[0].LockerNumber);
        Assert.AreEqual("JOSÉ PEÑA",padded[0].Name);
        Assert.AreEqual("notRequested",padded[0].HaciendaStatus);
        Assert.AreEqual("pending",padded[2].HaciendaStatus);
        Assert.AreEqual(1,(await store.List(1,25,"CF010846",default)).Total);
        Assert.AreEqual(1,(await store.List(1,25,"CF10846",default)).Total);
        var preview=new HistoricalExcelPreview(2,0,0,0,[],0,2,0,2,0,0,0,10846);
        var excel=new ParsedHistoricalExcel([new("CF010846",Data("")),new("CF00044",Data(""))],preview);
        var first=await sequence.ImportExcel(excel,"Excel retry","admin",default);
        Assert.AreEqual(1,first.Imported); Assert.AreEqual(1,first.AlreadyExisting);
        var retry=await sequence.ImportExcel(excel,"Excel retry","admin",default);
        Assert.AreEqual(0,retry.Imported); Assert.AreEqual(2,retry.AlreadyExisting);
        Assert.AreEqual(10848L,(await sequence.Read(default)).NextNumber);
        Assert.AreEqual(0,await db.Outbox.CountAsync(x=>x.EventType=="notifications.notification.requested"));
        try { await sequence.Configure(10847,10848,"Invalid","admin",default); Assert.Fail("Cannot decrease."); }
        catch(LockerSequenceException e) { Assert.AreEqual("courier.sequence.changed_or_cannot_decrease",e.Code); }
        try { await sequence.Configure(10850,1,"Stale","admin",default); Assert.Fail("Cannot use stale expected value."); }
        catch(LockerSequenceException e) { Assert.AreEqual("courier.sequence.changed_or_cannot_decrease",e.Code); }
        state=await sequence.Configure(10850,10848,"Migration completed","admin",default);
        Assert.IsTrue(state.AutomaticEnabled); Assert.AreEqual(10850L,state.NextNumber);
        try { await sequence.Import(new([new("CF10849",Data("123456783"))],"Late import"),"admin",default); Assert.Fail("Import must be closed."); }
        catch(LockerSequenceException e) { Assert.AreEqual("courier.sequence.import_closed",e.Code); }
        var results=await Task.WhenAll(Enumerable.Range(0,8).Select(async i=>
        {
            await using var concurrentDb=new ServiceDbContext(options);
            var concurrentStore=new LockerStore(concurrentDb);
            var item=new MiamiLocker{Id=Guid.NewGuid(),Identification=(223456780+i).ToString(),Name="Concurrent",CreatedAtUtc=DateTimeOffset.UtcNow,CreatedBy="test"};
            return await concurrentStore.Create(item,x=>[new OutboxEvent{Id=Guid.NewGuid(),EventType="test",PayloadJson="{}",CreatedAtUtc=DateTimeOffset.UtcNow,NextAttemptAtUtc=DateTimeOffset.UtcNow}],default);
        }));
        CollectionAssert.AreEqual(Enumerable.Range(10850,8).Select(i=>(long)i).ToArray(),results.Select(x=>x.Number).OrderBy(x=>x).ToArray());
        var page=await store.List(1,25,"cf10851",default);
        Assert.AreEqual(1,page.Total);
        Assert.AreEqual("CF10851",((List<MiamiLocker>)page.Items).Single().LockerNumber);
        Assert.AreEqual(10858L,(await sequence.Read(default)).NextNumber);
        Assert.AreEqual(8,await db.Outbox.CountAsync(x=>x.EventType=="test"));
        var removed = await store.Get(results[0].Id,default);
        Assert.IsNotNull(removed);
        var revision=removed!.Revision;
        removed.IsActive=false; removed.Revision++; removed.UpdatedBy="supervisor"; removed.UpdatedAtUtc=DateTimeOffset.UtcNow;
        Assert.IsTrue(await store.Update(removed,revision,[LockerEvents.Invalidation(removed)],default));
        Assert.IsNull(await store.Get(removed.Id,default));
        Assert.IsTrue(await store.Exists(removed.Id,default));
        Assert.AreEqual(0,(await store.List(1,25,removed.LockerNumber,default)).Total);
        Assert.AreEqual(10858L,(await sequence.Read(default)).NextNumber);
    }
}
