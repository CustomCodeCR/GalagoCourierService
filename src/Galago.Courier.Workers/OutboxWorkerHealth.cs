namespace Galago.Courier.Workers;

/// <summary>Readiness is based on actual outbox progress, not merely a running process.</summary>
public sealed class OutboxWorkerHealth
{
    private long lastSuccessUtcTicks;
    public void Record(bool successful, DateTimeOffset now) =>
        Interlocked.Exchange(ref lastSuccessUtcTicks, successful ? now.UtcTicks : 0);

    public bool IsReady(DateTimeOffset now)
    {
        var last = Interlocked.Read(ref lastSuccessUtcTicks);
        var elapsed = now.UtcTicks - last;
        return last != 0 && elapsed >= 0 && elapsed <= TimeSpan.FromSeconds(30).Ticks;
    }
}
