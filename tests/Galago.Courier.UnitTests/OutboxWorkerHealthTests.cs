using Galago.Courier.Workers;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Galago.Courier.UnitTests;

[TestClass]
public sealed class OutboxWorkerHealthTests
{
    [TestMethod]
    public void HealthRequiresRecentSuccessfulCycle()
    {
        var health = new OutboxWorkerHealth();
        var now = DateTimeOffset.UtcNow;
        Assert.IsFalse(health.IsReady(now));
        health.Record(true, now);
        Assert.IsTrue(health.IsReady(now.AddSeconds(5)));
        Assert.IsFalse(health.IsReady(now.AddSeconds(31)));
        health.Record(false, now.AddSeconds(10));
        Assert.IsFalse(health.IsReady(now.AddSeconds(11)));
        health.Record(true, now.AddSeconds(12));
        Assert.IsTrue(health.IsReady(now.AddSeconds(13)));
    }
}
