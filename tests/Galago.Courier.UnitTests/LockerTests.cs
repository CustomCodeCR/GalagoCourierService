using Galago.Courier.Application;
using Galago.Courier.Domain;
using Galago.Courier.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Diagnostics;
using System.Text.Json;
namespace Galago.Courier.UnitTests;
[TestClass] public class LockerTests
{
    [TestMethod] public void NormalizesIdentificationAndFormatsNumber()
    { Assert.AreEqual("123456789", LockerRules.NormalizeIdentification("1-2345-6789")); Assert.AreEqual("CF10848", MiamiLocker.FormatNumber(10848)); Assert.AreEqual("CF10849", MiamiLocker.FormatNumber(10849)); Assert.AreEqual("CF100000", MiamiLocker.FormatNumber(100000)); Assert.AreEqual("CF1", MiamiLocker.FormatNumber(1)); }
    [TestMethod] public void SjoAccountIsIndependentAndAppearsOnceInShippingSuite()
    {
        Assert.AreEqual("SJO609340", LockerRules.NormalizeSjoAccount(" sjo609340 "));
        Assert.IsNull(LockerRules.NormalizeSjoAccount(""));
        try { LockerRules.NormalizeSjoAccount("CF10848"); Assert.Fail("CF is not a valid SJO account."); }
        catch (ArgumentException) { }
        var item = new MiamiLocker { Number=10848, Name="Test", Email="test@example.invalid", SjoAccountNumber="SJO609340", Address2USA="STE 689 SJO609340" };
        Assert.AreEqual("CF10848", item.LockerNumber);
        Assert.AreEqual("STE 689 SJO609340", LockerEvents.ShippingAddress2(item));
        item.Address2USA="STE 689";
        Assert.AreEqual("STE 689 SJO609340", LockerEvents.ShippingAddress2(item));
        var pdf = new AssignmentPdf();
        Assert.IsTrue(PdfText(pdf.Render(item)).Contains("STE 689 SJO609340"));
        using var json = JsonDocument.Parse(new LockerEvents(pdf).Email(item, Guid.NewGuid()).PayloadJson);
        Assert.IsTrue(json.RootElement.GetProperty("body").GetString()!.Contains("STE 689 SJO609340"));
        Assert.IsFalse(LockerEvents.Invalidation(item).PayloadJson.Contains("SJO609340"));
    }
    [TestMethod] public void NewDefaultsAndCustomAddressAreIndependent()
    {
        var request = new Galago.Courier.Contracts.LockerRequest("123456789","Executive","Client","test@example.invalid","555",null!,null!,null!,null!);
        var defaults=LockerRules.WithCreateDefaults(request);
        var item=new MiamiLocker();
        LockerRules.Apply(item,defaults);
        Assert.AreEqual("SJO609340",item.SjoAccountNumber);
        Assert.AreEqual("1350 NW 121ST AVE",item.Address1USA);
        Assert.AreEqual("STE 689 EDIFICIO IFS PUERTA 1 SJO609340",LockerEvents.ShippingAddress2(item));
        Assert.AreEqual("33182-1542",item.PostalCodeUSA);
        LockerRules.Apply(item,defaults with { SjoAccountNumber="SJO123", CityUSA="Doral", StateUSA="Florida", Address2USA="Suite 12" });
        Assert.AreEqual("Suite 12 SJO123",LockerEvents.ShippingAddress2(item));
        Assert.AreEqual("Doral",item.CityUSA);
        var text = PdfText(new AssignmentPdf().Render(item));
        StringAssert.Contains(text, "7006-8909");
        StringAssert.Contains(text, "Doral");
        Assert.AreEqual(2, System.Text.RegularExpressions.Regex.Matches(text, @"Suite 12\s+SJO123").Count);
        Assert.IsFalse(text.Contains("SJO609340"));
        Assert.IsFalse(text.Contains("{{"));
    }
    [TestMethod] public void OnlyCustomerNameIsNormalizedToUppercase()
    {
        var item = new MiamiLocker();
        var request = new Galago.Courier.Contracts.LockerRequest("123456789", "Executive Name", "  María José Peña  ", "test@example.invalid", "555", null!, null!, null!, null!);
        LockerRules.Apply(item, LockerRules.WithCreateDefaults(request));
        Assert.AreEqual("MARÍA JOSÉ PEÑA", item.Name);
        Assert.AreEqual("Executive Name", item.Executive);
        Assert.AreEqual("test@example.invalid", item.Email);
    }
    [TestMethod] public void PdfAndEmailContainAssignment()
    {
        var item = new MiamiLocker { Id=Guid.NewGuid(), Number=10848, Name="Cliente de prueba", Email="test@example.invalid", Address1USA="Test street", Address2USA="Suite 1", PostalCodeUSA="33182", PhoneUSA="555-0100" };
        var pdf = new AssignmentPdf();
        var bytes = pdf.Render(item);
        var body = PdfText(bytes);
        Assert.IsTrue(bytes.AsSpan(0,5).SequenceEqual("%PDF-"u8));
        StringAssert.Contains(body, "CF10848");
        StringAssert.Contains(body, "CONFIRMACIÓN DE ASIGNACIÓN");
        StringAssert.Contains(body, "Address line 1");
        StringAssert.Contains(body, "Cliente de prueba");
        Assert.IsFalse(body.Contains("{{"));
        var operation=Guid.NewGuid(); var e=new LockerEvents(pdf).Email(item,operation);
        using var json=JsonDocument.Parse(e.PayloadJson);
        Assert.AreEqual(operation,e.Id); Assert.AreEqual("Email",json.RootElement.GetProperty("channel").GetString());
        Assert.AreEqual("Asignación de casillero Miami - CF10848",json.RootElement.GetProperty("subject").GetString());
        Assert.AreEqual(1, json.RootElement.GetProperty("recipients").GetArrayLength());
        Assert.AreEqual(item.Email, json.RootElement.GetProperty("recipients")[0].GetProperty("address").GetString());
        var cc = json.RootElement.GetProperty("payload").GetProperty("cc");
        Assert.AreEqual(1, cc.GetArrayLength());
        Assert.AreEqual("ventas2@cargalotodousa.com", cc[0].GetString());
        Assert.AreEqual("Asignacion-CF10848.pdf",json.RootElement.GetProperty("payload").GetProperty("attachments")[0].GetProperty("fileName").GetString());
        Assert.IsTrue(json.RootElement.GetProperty("body").GetString()!.Contains("CF10848 Cliente de prueba"));
        var attachment = Convert.FromBase64String(json.RootElement.GetProperty("payload").GetProperty("attachments")[0].GetProperty("contentBase64").GetString()!);
        StringAssert.Contains(PdfText(attachment), "CF10848 Cliente de prueba");
        Assert.AreEqual("application/pdf",json.RootElement.GetProperty("payload").GetProperty("attachments")[0].GetProperty("contentType").GetString());
        var invalidation=LockerEvents.Invalidation(item);
        Assert.IsFalse(invalidation.PayloadJson.Contains(item.Email));
        using var envelope=JsonDocument.Parse(invalidation.PayloadJson);
        Assert.AreEqual($"courier:miami-locker:{item.Id:D}",envelope.RootElement.GetProperty("audienceRef").GetString());
        using var sequence=JsonDocument.Parse(LockerEvents.SequenceInvalidation(10849).PayloadJson);
        Assert.AreEqual($"courier:sequence:{LockerEvents.SequenceResourceId:D}",sequence.RootElement.GetProperty("audienceRef").GetString());
    }

    [TestMethod] public void InvalidPdfCannotBeEnqueued()
    {
        var item = new MiamiLocker { Id=Guid.NewGuid(), Number=10848, Name="Test", Email="test@example.invalid" };
        Assert.ThrowsExactly<InvalidOperationException>(() => new LockerEvents(new InvalidAssignmentDocument()).Email(item, Guid.NewGuid()));
    }
    private sealed class InvalidAssignmentDocument : IAssignmentDocument
    {
        public byte[] Render(MiamiLocker item) => [1, 2, 3];
    }

    private static string PdfText(byte[] bytes)
    {
        var folder = Directory.CreateTempSubdirectory("courier-test-");
        try
        {
            var pdf = Path.Combine(folder.FullName, "sample.pdf");
            File.WriteAllBytes(pdf, bytes);
            var info = new ProcessStartInfo("pdftotext") { UseShellExecute=false, RedirectStandardOutput=true };
            info.ArgumentList.Add("-layout"); info.ArgumentList.Add(pdf); info.ArgumentList.Add("-");
            using var process = Process.Start(info)!;
            var output = process.StandardOutput.ReadToEndAsync();
            if (!process.WaitForExit(10000)) { process.Kill(true); Assert.Fail("pdftotext timed out"); }
            Assert.AreEqual(0, process.ExitCode);
            return output.GetAwaiter().GetResult();
        }
        finally { folder.Delete(true); }
    }

    [TestMethod] public void AssignmentEmailUsesBrandedHtmlAndEscapesCustomerFields()
    {
        var item = new MiamiLocker { Number=10848, Name="A & <script>alert(1)</script> {{attachments}}", Address1USA="1350 NW 121ST AVE", Address2USA="Suite 12", SjoAccountNumber="SJO123", CityUSA="Doral", StateUSA="Florida", PostalCodeUSA="33182", PhoneUSA="555-0100" };
        var html = AssignmentEmail.Render(item);
        StringAssert.StartsWith(html, "<!DOCTYPE html>");
        StringAssert.Contains(html, "CargaloTodo");
        StringAssert.Contains(html, "CF10848");
        StringAssert.Contains(html, "Suite 12 SJO123");
        StringAssert.Contains(html, "A &amp; &lt;script&gt;");
        StringAssert.Contains(html, "https://wa.me/50670068909");
        StringAssert.Contains(html, "Asignacion-CF10848.pdf");
        Assert.IsFalse(html.Contains("<script>"));
        Assert.IsFalse(html.Contains("{{attachments}}"));
        Assert.IsFalse(html.Contains("[[NAME]]"));
        Assert.IsFalse(html.Contains("Correo / Email"));
        StringAssert.Contains(html, "mailto:info@cargalotodousa.com");
        Assert.IsFalse(AssignmentEmail.Render(item, true).Contains("Correo / Email"));
    }

    [TestMethod] public async Task AssignmentTestOnlyEnqueuesAndNeverCreatesOrChangesSequence()
    {
        var store = new TestOnlyStore();
        var handler = new TestAssignmentHandler(store, new LockerEvents(new AssignmentPdf()));
        var request = new Galago.Courier.Contracts.LockerRequest("", "Executive", "Cliente de ejemplo", "test@example.invalid", "555", null!, null!, null!, null!);
        var operation = Guid.NewGuid();
        Assert.IsTrue(await handler.HandleAsync(request, "actor", operation, CancellationToken.None));
        Assert.IsFalse(await handler.HandleAsync(request, "actor", operation, CancellationToken.None));
        Assert.AreEqual(1, store.Events.Count);
        var message = store.Events.Single();
        Assert.AreEqual("notifications.notification.requested", message.EventType);
        using var json = JsonDocument.Parse(message.PayloadJson);
        var root = json.RootElement;
        Assert.AreEqual("[PRUEBA] Asignación de casillero Miami - CF-PRUEBA", root.GetProperty("subject").GetString());
        Assert.AreEqual("miami-locker-test", root.GetProperty("entityType").GetString());
        Assert.AreEqual("test@example.invalid", root.GetProperty("recipients")[0].GetProperty("address").GetString());
        Assert.AreEqual(1, root.GetProperty("recipients").GetArrayLength());
        var cc = root.GetProperty("payload").GetProperty("cc");
        Assert.AreEqual(1, cc.GetArrayLength());
        Assert.AreEqual("ventas2@cargalotodousa.com", cc[0].GetString());
        StringAssert.Contains(root.GetProperty("body").GetString()!, "No es una asignación válida");
        Assert.IsFalse(root.TryGetProperty("attachments", out _));
        var attachment = root.GetProperty("payload").GetProperty("attachments")[0];
        Assert.AreEqual("Asignacion-CF-PRUEBA.pdf", attachment.GetProperty("fileName").GetString());
        var pdfText = PdfText(Convert.FromBase64String(attachment.GetProperty("contentBase64").GetString()!));
        StringAssert.Contains(pdfText, "CF-PRUEBA");
        StringAssert.Contains(pdfText, "PRUEBA - CLIENTE DE EJEMPLO");
        Assert.IsFalse(LockerRules.TryParseHistoricalCode(TestAssignmentHandler.TestCode, out _, out _));
    }

    private sealed class TestOnlyStore : ILockerStore
    {
        public List<OutboxEvent> Events { get; } = [];
        public Task<bool> Enqueue(OutboxEvent item, CancellationToken ct)
        {
            if (Events.Any(e => e.Id == item.Id)) return Task.FromResult(false);
            Events.Add(item); return Task.FromResult(true);
        }
        public Task<MiamiLocker?> Get(Guid id, CancellationToken ct) => throw new InvalidOperationException("Test must not query lockers");
        public Task<bool> Exists(Guid id, CancellationToken ct) => throw new InvalidOperationException("Test must not query lockers");
        public Task<Galago.Courier.Contracts.LockerPage> List(int page, int size, string? search, CancellationToken ct) => throw new InvalidOperationException("Test must not query lockers");
        public Task<MiamiLocker> Create(MiamiLocker item, Func<MiamiLocker, OutboxEvent[]> events, CancellationToken ct) => throw new InvalidOperationException("Test must not create a locker");
        public Task<bool> Update(MiamiLocker item, long expectedRevision, OutboxEvent[] events, CancellationToken ct) => throw new InvalidOperationException("Test must not update a locker");
    }
}
