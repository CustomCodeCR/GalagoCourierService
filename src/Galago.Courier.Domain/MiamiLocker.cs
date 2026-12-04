namespace Galago.Courier.Domain;

public sealed class MiamiLocker
{
    public Guid Id { get; set; }
    public long Number { get; set; }
    public string? HistoricalCode { get; set; }
    public string LockerNumber => HistoricalCode ?? FormatNumber(Number);
    public string HaciendaStatus { get; set; } = "notRequested";
    public int HaciendaAttempts { get; set; }
    public DateTimeOffset? HaciendaNextAttemptAtUtc { get; set; }
    public static string FormatNumber(long number) => "CF" + number.ToString(System.Globalization.CultureInfo.InvariantCulture);
    public string? SjoAccountNumber { get; set; }
    public string Identification { get; set; } = "";
    public string Executive { get; set; } = "";
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Address1USA { get; set; } = "";
    public string Address2USA { get; set; } = "";
    public string PhoneUSA { get; set; } = "";
    public string CityUSA { get; set; } = "Miami";
    public string StateUSA { get; set; } = "Florida";
    public string PostalCodeUSA { get; set; } = "";
    public DateTimeOffset CreatedAtUtc { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTimeOffset? UpdatedAtUtc { get; set; }
    public string? UpdatedBy { get; set; }
    public long Revision { get; set; } = 1;
    public bool IsActive { get; set; } = true;
}

public sealed class OutboxEvent
{
    public Guid Id { get; set; }
    public string EventType { get; set; } = "";
    public string PayloadJson { get; set; } = "";
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset NextAttemptAtUtc { get; set; }
    public DateTimeOffset? PublishedAtUtc { get; set; }
    public int Attempts { get; set; }
    public string? LastError { get; set; }
}
public sealed class InboxEvent
{
    public Guid EventId { get; set; }
    public DateTimeOffset ProcessedAtUtc { get; set; }
}
