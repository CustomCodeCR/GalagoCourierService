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
        Assert.AreNotEqual(ids[0],ids[1]); Assert.AreEqual(2,await db.Outbox.CountAsync());
    }
}
