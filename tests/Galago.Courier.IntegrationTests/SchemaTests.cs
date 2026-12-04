using Galago.Courier.Domain;
using Galago.Courier.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
namespace Galago.Courier.IntegrationTests;
[TestClass] public class SchemaTests
{
    [TestMethod] public async Task AllocatesUniqueNumbersAndCommitsOutbox()
    {
        var cs=Environment.GetEnvironmentVariable("COURIER_TEST_POSTGRES");
        if(string.IsNullOrWhiteSpace(cs)) { Assert.Inconclusive("Dedicated test PostgreSQL required."); return; }
        var options=new DbContextOptionsBuilder<ServiceDbContext>().UseNpgsql(cs).Options;
        await using var db=new ServiceDbContext(options);
        await db.Database.MigrateAsync();
        var store=new LockerStore(db); var ids=new List<long>();
        foreach(var id in new[]{"123456789","123456780"})
        {
            var locker=new MiamiLocker{Id=Guid.NewGuid(),Identification=id,Name="Test",CreatedAtUtc=DateTimeOffset.UtcNow,CreatedBy="test"};
            var saved=await store.Create(locker, x=>[new OutboxEvent{Id=Guid.NewGuid(),EventType="test",PayloadJson="{}",CreatedAtUtc=DateTimeOffset.UtcNow,NextAttemptAtUtc=DateTimeOffset.UtcNow}],default);
            ids.Add(saved.Number);
        }
        Assert.AreEqual(10848L,ids[0]); Assert.AreEqual(10849L,ids[1]); Assert.AreEqual(2,await db.Outbox.CountAsync());
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(async i =>
        {
            await using var concurrentDb = new ServiceDbContext(options);
            var concurrentStore = new LockerStore(concurrentDb);
            var locker = new MiamiLocker { Id=Guid.NewGuid(), Identification=(223456780+i).ToString(), Name="Concurrent", CreatedAtUtc=DateTimeOffset.UtcNow, CreatedBy="test" };
            return await concurrentStore.Create(locker, _=>[], default);
        }));
        CollectionAssert.AreEqual(Enumerable.Range(10850,8).Select(i=>(long)i).ToArray(),results.Select(x=>x.Number).OrderBy(x=>x).ToArray());
        var page = await store.List(1,25,"cf10849",default);
        Assert.AreEqual(1,page.Total);
        Assert.AreEqual("CF10849", ((List<MiamiLocker>)page.Items).Single().LockerNumber);
    }
}
