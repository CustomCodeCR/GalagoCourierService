using System.Net.Mail;
using System.Text.Json;
using System.Text.RegularExpressions;
using CustomCodeFramework.Cqrs.Commands;
using CustomCodeFramework.Cqrs.Queries;
using Galago.Courier.Contracts;
using Galago.Courier.Domain;

namespace Galago.Courier.Application;

public interface ILockerStore
{
    Task<MiamiLocker?> Get(Guid id, CancellationToken ct);
    Task<bool> Exists(Guid id, CancellationToken ct);
    Task<LockerPage> List(int page, int size, string? search, CancellationToken ct);
    Task<MiamiLocker> Create(MiamiLocker item, Func<MiamiLocker, OutboxEvent[]> events, CancellationToken ct);
    Task<bool> Update(MiamiLocker item, long expectedRevision, OutboxEvent[] events, CancellationToken ct);
    Task<bool> Enqueue(OutboxEvent item, CancellationToken ct);
}
public interface ILockerSequenceStore
{
    Task<LockerSequenceState> Read(CancellationToken ct);
    Task<LockerSequenceState> Configure(long next, long expected, string reason, string actor, CancellationToken ct);
    Task<IReadOnlyList<MiamiLocker>> Import(ImportLockersRequest request, string actor, CancellationToken ct);
    Task<HistoricalExcelResult> ImportExcel(ParsedHistoricalExcel parsed, string reason, string actor, CancellationToken ct);
}
public sealed class LockerSequenceException(string code) : Exception(code) { public string Code { get; } = code; }
public interface IHaciendaLookup { Task<HaciendaTaxpayer?> Lookup(string identification, CancellationToken ct); }
public interface IAssignmentDocument { byte[] Render(MiamiLocker item); }
public sealed class LockerConflictException : Exception { }
public sealed record CreateLockerCommand(LockerRequest Request, string Actor) : ICommand<MiamiLocker>;
public sealed record GetLockerQuery(Guid Id) : IQuery<MiamiLocker?>;

public static class LockerRules
{
    public static string NormalizeIdentification(string value)
    {
        var id = Regex.Replace(value ?? "", @"[\s-]", "");
        if (!Regex.IsMatch(id, @"^[0-9]{9,12}$")) throw new ArgumentException("Identificación inválida.");
        return id;
    }
    static string Required(string? value, int max)
    {
        var result = value?.Trim() ?? "";
        if (result.Length == 0 || result.Length > max || result.Any(char.IsControl)) throw new ArgumentException("Campo requerido o inválido.");
        return result;
    }
    public static bool TryNormalizeIdentification(string? value, out string id)
    {
        id = Regex.Replace(value ?? "", @"[\s-]", "");
        return Regex.IsMatch(id, @"\A[0-9]{9,12}\z");
    }
    public static string NormalizeName(string? value) => Required(Required(value, 200).ToUpperInvariant(), 200);
    static string Optional(string? value, int max)
    {
        var result = value?.Trim() ?? "";
        if (result.Length > max || result.Any(char.IsControl)) throw new ArgumentException("Campo histórico inválido.");
        return result;
    }
    public static bool CanNotify(MiamiLocker item) => MailAddress.TryCreate(item.Email, out var parsed) && parsed.Address == item.Email;
    public static bool TryParseHistoricalCode(string? value, out string code, out long number)
    {
        code = (value ?? "").Trim().ToUpperInvariant();
        number = 0;
        return code.Length <= 32 && Regex.IsMatch(code, @"\ACF[0-9]+\z") &&
            long.TryParse(code[2..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out number) &&
            number > 0 && number < long.MaxValue;
    }
    public static void QueueHacienda(MiamiLocker item)
    {
        item.HaciendaAttempts = 0;
        item.HaciendaStatus = string.IsNullOrWhiteSpace(item.Identification) ? "notRequested" :
            TryNormalizeIdentification(item.Identification, out _) ? "pending" : "invalid";
        item.HaciendaNextAttemptAtUtc = item.HaciendaStatus == "pending" ? DateTimeOffset.UtcNow : null;
    }
    public static string? NormalizeSjoAccount(string? value)
    {
        var code = value?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(code)) return null;
        if (!Regex.IsMatch(code, @"\ASJO[0-9]{1,29}\z")) throw new ArgumentException("Número de cuenta SJO inválido.");
        return code;
    }
    public static LockerRequest WithCreateDefaults(LockerRequest request) => request with
    {
        SjoAccountNumber = request.SjoAccountNumber ?? "SJO609340",
        Address1USA = request.Address1USA ?? "1350 NW 121ST AVE",
        Address2USA = request.Address2USA ?? "STE 689 EDIFICIO IFS PUERTA 1",
        PhoneUSA = request.PhoneUSA ?? "+1 (305) 714-0023",
        PostalCodeUSA = request.PostalCodeUSA ?? "33182-1542",
        CityUSA = request.CityUSA ?? "Miami",
        StateUSA = request.StateUSA ?? "Florida"
    };
    public static void Apply(MiamiLocker item, LockerRequest request)
    {
        var historical = item.HistoricalCode is not null;
        item.Identification = historical
            ? (TryNormalizeIdentification(request.Identification, out var normalized) ? normalized : Optional(request.Identification, 64))
            : (string.IsNullOrWhiteSpace(request.Identification) ? "" : NormalizeIdentification(request.Identification));
        // Older clients omit the additive field: preserve an already assigned account.
        if (request.SjoAccountNumber is not null) item.SjoAccountNumber = NormalizeSjoAccount(request.SjoAccountNumber);
        item.Executive = Required(request.Executive, 200);
        item.Name = NormalizeName(request.Name);
        item.Email = historical ? Optional(request.Email, 254) : Required(request.Email, 254);
        if (!historical && !CanNotify(item)) throw new ArgumentException("Correo inválido.");
        item.Phone = historical ? Optional(request.Phone, 40) : Required(request.Phone, 40);
        item.Address1USA = Required(request.Address1USA, 200);
        item.Address2USA = Required(request.Address2USA, 200);
        item.PhoneUSA = Required(request.PhoneUSA, 40);
        if (request.CityUSA is not null) item.CityUSA = Required(request.CityUSA, 100);
        if (request.StateUSA is not null) item.StateUSA = Required(request.StateUSA, 100);
        item.PostalCodeUSA = Required(request.PostalCodeUSA, 12);
        if (!Regex.IsMatch(item.PostalCodeUSA, @"^[0-9]{5}(-[0-9]{4})?$")) throw new ArgumentException("Código postal inválido.");
    }
}

public sealed class LockerEvents(IAssignmentDocument pdf)
{
    public static string ShippingAddress2(MiamiLocker item)
    {
        if (string.IsNullOrEmpty(item.SjoAccountNumber)) return item.Address2USA;
        // The account is authoritative; avoid duplicating a legacy trailing SJO code.
        var suite = Regex.Replace(item.Address2USA.Trim(), @"(?:^|\s+)SJO[0-9]+\z", "", RegexOptions.IgnoreCase).TrimEnd();
        return string.IsNullOrEmpty(suite) ? item.SjoAccountNumber : $"{suite} {item.SjoAccountNumber}";
    }
    public static string[] AddressLines(MiamiLocker item) => [
        $"Nombre completo: {item.LockerNumber} {item.Name}",
        $"Dirección 1: {item.Address1USA}",
        $"Dirección 2: {ShippingAddress2(item)}",
        $"Ciudad: {item.CityUSA}", $"Estado: {item.StateUSA}",
        $"Código postal: {item.PostalCodeUSA}", "País: United States",
        $"Teléfono: {item.PhoneUSA}", "Email: info@cargalotodousa.com"
    ];
    public static OutboxEvent Invalidation(MiamiLocker item)
    {
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        return new OutboxEvent { Id = id, EventType = "courier.miami-locker.changed.v1", CreatedAtUtc = now, NextAttemptAtUtc = now,
            PayloadJson = JsonSerializer.Serialize(new { eventId = id, eventType = "courier.miami-locker.changed.v1", schemaVersion = 1,
                aggregateType = "miami-locker", aggregateId = item.Id.ToString("D"), aggregateVersion = item.Revision, occurredAtUtc = now,
                producer = "GalagoCourierService", correlationId = id.ToString("D"), audienceRef = $"courier:miami-locker:{item.Id:D}",
                payload = new { changedFields = new[] { "locker" } } }) };
    }
    public static readonly Guid SequenceResourceId = Guid.Parse("00000000-0000-4000-8000-000000000065");
    public static OutboxEvent SequenceInvalidation(long next)
    {
        var id=Guid.NewGuid(); var now=DateTimeOffset.UtcNow;
        return new OutboxEvent { Id=id, EventType="courier.sequence.changed.v1", CreatedAtUtc=now, NextAttemptAtUtc=now,
            PayloadJson=JsonSerializer.Serialize(new { eventId=id,eventType="courier.sequence.changed.v1",schemaVersion=1,
                aggregateType="sequence",aggregateId=SequenceResourceId.ToString("D"),aggregateVersion=next,occurredAtUtc=now,
                producer="GalagoCourierService",correlationId=id.ToString("D"),audienceRef=$"courier:sequence:{SequenceResourceId:D}",
                payload=new {changedFields=new[]{"sequence"}}}) };
    }
    public OutboxEvent Email(MiamiLocker item, Guid operationId, bool isTest = false)
    {
        var now = DateTimeOffset.UtcNow;
        var document = pdf.Render(item);
        if (document.Length < 5 || !document.AsSpan(0, 5).SequenceEqual("%PDF-"u8))
            throw new InvalidOperationException("Assignment document is not a valid PDF.");
        if (document.Length > 20 * 1024 * 1024)
            throw new InvalidOperationException("Assignment document exceeds the email attachment size limit.");
        return new OutboxEvent { Id = operationId, EventType = "notifications.notification.requested", CreatedAtUtc = now, NextAttemptAtUtc = now,
            PayloadJson = JsonSerializer.Serialize(new {
                notificationType = "courier.miami-locker.assigned", channel = "Email", entityType = isTest ? "miami-locker-test" : "miami-locker", entityId = item.Id.ToString("D"),
                idempotencyKey = $"courier:locker:{item.Id:D}:{operationId:D}", subject = (isTest ? "[PRUEBA] " : "") + $"Asignación de casillero Miami - {item.LockerNumber}",
                body = AssignmentEmail.Render(item, isTest),
                recipients = new[] { new { address = item.Email, displayName = item.Name } }, maxAttempts = 3,
                payload = new {
                    cc = new[] { "ventas2@cargalotodousa.com" },
                    attachments = new[] { new { fileName = $"Asignacion-{item.LockerNumber}.pdf", contentType = "application/pdf", contentBase64 = Convert.ToBase64String(document) } }
                }
            }) };
    }
}

public sealed class CreateLockerHandler(ILockerStore store, LockerEvents events) : ICommandHandler<CreateLockerCommand, MiamiLocker>
{
    public Task<MiamiLocker> HandleAsync(CreateLockerCommand command, CancellationToken cancellationToken = default)
    {
        var item = new MiamiLocker { Id = Guid.NewGuid(), CreatedAtUtc = DateTimeOffset.UtcNow, CreatedBy = command.Actor };
        LockerRules.Apply(item, LockerRules.WithCreateDefaults(command.Request));
        return store.Create(item, saved => [LockerEvents.Invalidation(saved), events.Email(saved, Guid.NewGuid())], cancellationToken);
    }
}
public sealed class GetLockerHandler(ILockerStore store) : IQueryHandler<GetLockerQuery, MiamiLocker?>
{
    public Task<MiamiLocker?> HandleAsync(GetLockerQuery query, CancellationToken cancellationToken = default) => store.Get(query.Id, cancellationToken);
}

// A synthetic assignment goes through the same durable notification pipeline, without
// creating a customer, consuming a sequence value or publishing a locker invalidation.
public sealed class TestAssignmentHandler(ILockerStore store, LockerEvents events)
{
    public const string TestCode = "CF-PRUEBA";
    public Task<bool> HandleAsync(LockerRequest request, string actor, Guid operationId, CancellationToken ct)
    {
        if (operationId == Guid.Empty || string.IsNullOrWhiteSpace(actor))
            throw new ArgumentException("Operación de prueba inválida.");
        var eventId = new Guid(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes($"courier:assignment-test:{actor}:{operationId:D}")).AsSpan(0,16));
        var item = new MiamiLocker { Id = eventId, CreatedBy = actor, CreatedAtUtc = DateTimeOffset.UtcNow };
        // Validate as a new customer before assigning the deliberately non-numeric test code.
        LockerRules.Apply(item, LockerRules.WithCreateDefaults(request));
        item.HistoricalCode = TestCode;
        // The PDF uses the same approved template and is visibly invalid for actual shipping.
        item.Name = "PRUEBA - " + item.Name;
        return store.Enqueue(events.Email(item, eventId, isTest: true), ct);
    }
}
