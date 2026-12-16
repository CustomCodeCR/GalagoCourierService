using System.Security.Claims;
using System.Text.Json;
using CustomCodeFramework.Api.DependencyInjection;
using CustomCodeFramework.Api.Swagger;
using CustomCodeFramework.Auth.DependencyInjection;
using Galago.Courier.Application;
using Galago.Courier.Contracts;
using Galago.Courier.Infrastructure;
using Galago.Courier.Persistence;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
// Match the finite ecosystem header budget for granular JWT claims.
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestHeadersTotalSize = 128 * 1024;
    options.Limits.Http2.MaxRequestHeaderFieldSize = 128 * 1024;
});
builder.Services.AddCustomCodeApiWithSwagger(title: "Galago Courier Service", version: "v1");
builder.Services.AddCustomCodeAuth(builder.Configuration, addJwt: true, addApiKeys: false);
builder.Services.AddDbContext<ServiceDbContext>(o => o.UseNpgsql(builder.Configuration["Postgres:ConnectionString"] ?? throw new InvalidOperationException("Postgres connection required."), n => n.MigrationsHistoryTable("__EFMigrationsHistory", "courier")));
builder.Services.AddScoped<ILockerStore, LockerStore>();
builder.Services.AddScoped<ILockerSequenceStore, LockerSequenceStore>();
builder.Services.AddScoped<CreateLockerHandler>();
builder.Services.AddScoped<TestAssignmentHandler>();
builder.Services.AddScoped<GetLockerHandler>();
builder.Services.AddScoped<LockerEvents>();
builder.Services.AddSingleton<IAssignmentDocument, AssignmentPdf>();
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient<IHaciendaLookup, HaciendaLookup>(c => c.Timeout = TimeSpan.FromSeconds(9));
var app = builder.Build();
app.UseCustomCodeApi();
if (app.Environment.IsDevelopment()) app.UseCustomCodeSwagger();
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/health", () => Results.Ok(new { service = "GalagoCourierService", status = "Healthy", version = typeof(CreateLockerHandler).Assembly.GetName().Version?.ToString(3) })).AllowAnonymous();
app.MapGet("/ready", async Task<IResult> (ILockerSequenceStore sequence,CancellationToken ct) =>
{
    try { await sequence.Read(ct); return Results.Ok(new { service = "GalagoCourierService", status="Ready", version=typeof(CreateLockerHandler).Assembly.GetName().Version?.ToString(3) }); }
    catch (Exception) when (!ct.IsCancellationRequested) { return Results.StatusCode(503); }
}).AllowAnonymous();
var group = app.MapGroup("/api/courier/miami-lockers").RequireAuthorization();
group.MapGet("/sequence", async Task<IResult> (ILockerSequenceStore store,HttpContext http,CancellationToken ct) =>
    IsAdmin(http) ? Results.Ok(await store.Read(ct)) : Results.Forbid()).RequireAuthorization("Scope:galago.courier.sequence.view");
group.MapPut("/sequence", async Task<IResult> (ConfigureLockerSequenceRequest request,ILockerSequenceStore store,HttpContext http,CancellationToken ct) =>
{
    if(!IsAdmin(http) || Actor(http) is not { } actor) return Results.Forbid();
    try { return Results.Ok(await store.Configure(request.NextNumber,request.ExpectedNextNumber,request.Reason,actor,ct)); }
    catch(ArgumentException ex) { return Results.BadRequest(new { code="courier.sequence.invalid",message=ex.Message }); }
    catch(LockerSequenceException ex) { return Results.Conflict(new { code=ex.Code }); }
}).RequireAuthorization("Scope:galago.courier.sequence.edit");
group.MapPost("/historical-import",async Task<IResult> (ImportLockersRequest request,ILockerSequenceStore store,HttpContext http,CancellationToken ct) =>
{
    if(!IsAdmin(http) || Actor(http) is not { } actor) return Results.Forbid();
    try
    {
        if(request.ExcelBase64 is { } excel)
        {
            if(request.Rows is { Count: > 0 }) throw new ArgumentException("Envíe el Excel o JSON, no ambos.");
            var parsed=HistoricalExcel.Parse(excel);
            if(request.PreviewOnly)
            {
                if((await store.Read(ct)).AutomaticEnabled) throw new LockerSequenceException("courier.sequence.import_closed");
                return Results.Ok(parsed.Preview);
            }
            return Results.Ok(await store.ImportExcel(parsed,request.Reason,actor,ct));
        }
        if(request.PreviewOnly) throw new ArgumentException("Seleccione un archivo Excel.");
        return Results.Ok(await store.Import(request,actor,ct));
    }
    catch(ArgumentException ex) { return Results.BadRequest(new { code="courier.sequence.invalid_import",message=ex.Message }); }
    catch(LockerSequenceException ex) { return Results.Conflict(new { code=ex.Code }); }
}).RequireAuthorization("Scope:galago.courier.lockers.import");
group.MapGet("/", async (int? page, int? pageSize, string? search, ILockerStore store, CancellationToken ct) => Results.Ok(await store.List(page ?? 1, pageSize ?? 25, search, ct))).RequireAuthorization("Scope:galago.courier.lockers.view");
group.MapGet("/{id:guid}/realtime-access", async Task<IResult> (Guid id,ILockerStore store,CancellationToken ct) =>
    await store.Exists(id,ct) ? Results.Ok() : Results.NotFound()).RequireAuthorization("Scope:galago.courier.lockers.subscribe");
group.MapGet("/{id:guid}", async (Guid id, GetLockerHandler handler, CancellationToken ct) => await handler.HandleAsync(new GetLockerQuery(id), ct) is { } item ? Results.Ok(item) : Results.NotFound()).RequireAuthorization("Scope:galago.courier.lockers.view-detail");
group.MapGet("/hacienda/lookup", async Task<IResult> (string identificacion, IHaciendaLookup lookup, CancellationToken ct) =>
{
    try { return await lookup.Lookup(identificacion, ct) is { } taxpayer ? Results.Ok(taxpayer) : Results.NotFound(); }
    catch (ArgumentException) { return Results.BadRequest(new { code = "courier.hacienda.invalid_id" }); }
    catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return Results.Problem(statusCode:504, title:"Hacienda no respondió a tiempo."); }
    catch (HttpRequestException e) { return Results.Problem(statusCode:e.StatusCode == System.Net.HttpStatusCode.TooManyRequests ? 503 : 502, title:"Hacienda no está disponible."); }
    catch (JsonException) { return Results.Problem(statusCode:502, title:"Respuesta inválida de Hacienda."); }
}).RequireAuthorization("Scope:galago.courier.lockers.lookup-taxpayer");
// Test only: this endpoint never creates a locker or reads/updates the sequence.
group.MapPost("/test-assignment", async Task<IResult> (LockerRequest request, Guid operationId, TestAssignmentHandler handler, HttpContext http, CancellationToken ct) =>
{
    if (!IsAdmin(http) || Actor(http) is not { } actor) return Results.Forbid();
    if (operationId == Guid.Empty) return Results.BadRequest(new { code="courier.notification.operation_required" });
    try
    {
        var queued = await handler.HandleAsync(request, actor, operationId, ct);
        return Results.Accepted(value: new { operationId, queued, duplicate=!queued });
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { code="courier.locker.invalid", message=ex.Message }); }
}).RequireAuthorization("Scope:galago.courier.lockers.test-notification");
group.MapPost("/", async Task<IResult> (LockerRequest request, CreateLockerHandler handler, HttpContext http, CancellationToken ct) =>
{
    if (Actor(http) is not { } actor) return Results.Forbid();
    try { var item = await handler.HandleAsync(new CreateLockerCommand(request, actor), ct); return Results.Created($"/api/courier/miami-lockers/{item.Id}", item); }
    catch (ArgumentException ex) { return Results.BadRequest(new { code="courier.locker.invalid", message=ex.Message }); }
    catch (LockerSequenceException ex) { return Results.Conflict(new { code=ex.Code }); }
    catch (LockerConflictException) { return Results.Conflict(new { code="courier.locker.identification_exists" }); }
}).RequireAuthorization("Scope:galago.courier.lockers.create");
group.MapPut("/{id:guid}", async Task<IResult> (Guid id, long revision, LockerRequest request, ILockerStore store, HttpContext http, CancellationToken ct) =>
{
    if (Actor(http) is not { } actor) return Results.Forbid();
    var item = await store.Get(id, ct);
    if (item is null) return Results.NotFound();
    if (revision != item.Revision) return Results.Conflict(new { code="courier.locker.revision_conflict" });
    try {
        var priorId=item.Identification;
        var priorName=item.Name;
        LockerRules.Apply(item, request);
        if(item.HistoricalCode is not null)
        {
            if(item.Identification!=priorId) LockerRules.QueueHacienda(item);
            else if(item.Name!=priorName && item.HaciendaStatus=="pending")
            { item.HaciendaStatus="manual"; item.HaciendaNextAttemptAtUtc=null; }
        }
        item.Revision++; item.UpdatedBy=actor; item.UpdatedAtUtc=DateTimeOffset.UtcNow;
        return await store.Update(item, revision, [LockerEvents.Invalidation(item)], ct) ? Results.Ok(item) : Results.Conflict();
    } catch (ArgumentException ex) { return Results.BadRequest(new { code="courier.locker.invalid", message=ex.Message }); }
    catch (LockerConflictException) { return Results.Conflict(new { code="courier.locker.identification_exists" }); }
}).RequireAuthorization("Scope:galago.courier.lockers.edit");
group.MapDelete("/{id:guid}", async Task<IResult> (Guid id, long revision, ILockerStore store, HttpContext http, CancellationToken ct) =>
{
    if (Actor(http) is not { } actor) return Results.Forbid();
    var item = await store.Get(id, ct);
    if (item is null) return Results.NotFound();
    if (revision != item.Revision) return Results.Conflict(new { code = "courier.locker.revision_conflict" });
    item.IsActive = false; item.Revision++; item.UpdatedBy = actor; item.UpdatedAtUtc = DateTimeOffset.UtcNow;
    return await store.Update(item, revision, [LockerEvents.Invalidation(item)], ct)
        ? Results.Ok(new { deleted = true }) : Results.Conflict(new { code = "courier.locker.revision_conflict" });
}).RequireAuthorization("Scope:galago.courier.lockers.delete");
group.MapGet("/{id:guid}/pdf", async Task<IResult> (Guid id, ILockerStore store, IAssignmentDocument pdf, CancellationToken ct) =>
    await store.Get(id, ct) is { } item ? Results.File(pdf.Render(item), "application/pdf", $"Asignacion-{item.LockerNumber}.pdf") : Results.NotFound()
).RequireAuthorization("Scope:galago.courier.lockers.download-pdf");
group.MapPost("/{id:guid}/notifications", async Task<IResult> (Guid id, Guid operationId, ILockerStore store, LockerEvents events, CancellationToken ct) =>
{
    if (operationId == Guid.Empty) return Results.BadRequest(new { code="courier.notification.operation_required" });
    var item = await store.Get(id, ct);
    if (item is null) return Results.NotFound();
    if (!LockerRules.CanNotify(item)) return Results.BadRequest(new { code="courier.notification.invalid_email", message="El casillero no tiene un correo válido." });
    // Scope the retry key to this locker (same operation on different lockers must not collide).
    var scopedId = new Guid(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"{id:D}:{operationId:D}")).AsSpan(0,16));
    var created = await store.Enqueue(events.Email(item, scopedId), ct);
    return Results.Accepted(value: new { operationId, queued=created, duplicate=!created });
}).RequireAuthorization("Scope:galago.courier.lockers.notify");
static bool IsAdmin(HttpContext http) => http.User.Identity?.IsAuthenticated == true &&
    (new[] {"SuperAdmin","SuperUsuario","SuperUser"}.Any(http.User.IsInRole) ||
     http.User.Claims.Where(c=>c.Type is ClaimTypes.Role or "role" or "roles")
         .SelectMany(c=>c.Value.Split([',',';'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries))
         .Any(role=>new[]{"SuperAdmin","SuperUsuario","SuperUser"}.Contains(role,StringComparer.OrdinalIgnoreCase)));
static string? Actor(HttpContext http) => http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? http.User.FindFirstValue("sub");
if (app.Configuration.GetValue<bool>("Database:ApplyMigrations"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<ServiceDbContext>().Database.MigrateAsync();
}
await app.RunAsync();
