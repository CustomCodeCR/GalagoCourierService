using Galago.Courier.Application;
using Galago.Courier.Domain;
using Galago.Courier.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Text;
using System.Text.Json;
namespace Galago.Courier.UnitTests;
[TestClass] public class LockerTests
{
    [TestMethod] public void NormalizesIdentificationAndFormatsNumber()
    { Assert.AreEqual("123456789", LockerRules.NormalizeIdentification("1-2345-6789")); Assert.AreEqual("CF10848", MiamiLocker.FormatNumber(10848)); Assert.AreEqual("CF10849", MiamiLocker.FormatNumber(10849)); Assert.AreEqual("CF100000", MiamiLocker.FormatNumber(100000)); Assert.AreEqual("CF1", MiamiLocker.FormatNumber(1)); }
    [TestMethod] public void PdfAndEmailContainAssignment()
    {
        var item = new MiamiLocker { Id=Guid.NewGuid(), Number=10848, Name="Cliente de prueba", Email="test@example.invalid", Address1USA="Test street", Address2USA="Suite 1", PostalCodeUSA="33182", PhoneUSA="555-0100" };
        var pdf = new AssignmentPdf();
        var body = Encoding.ASCII.GetString(pdf.Render(item));
        Assert.IsTrue(body.StartsWith("%PDF-1.4")); Assert.IsTrue(body.Contains("CF10848"));
        var operation=Guid.NewGuid(); var e=new LockerEvents(pdf).Email(item,operation);
        using var json=JsonDocument.Parse(e.PayloadJson);
        Assert.AreEqual(operation,e.Id); Assert.AreEqual("Email",json.RootElement.GetProperty("channel").GetString());
        Assert.AreEqual("Asignación de casillero Miami - CF10848",json.RootElement.GetProperty("subject").GetString());
        Assert.AreEqual("Asignacion-CF10848.pdf",json.RootElement.GetProperty("attachments")[0].GetProperty("fileName").GetString());
        Assert.IsTrue(json.RootElement.GetProperty("body").GetString()!.Contains("CF10848 Cliente de prueba"));
        Assert.AreEqual("application/pdf",json.RootElement.GetProperty("attachments")[0].GetProperty("contentType").GetString());
        var invalidation=LockerEvents.Invalidation(item);
        Assert.IsFalse(invalidation.PayloadJson.Contains(item.Email));
        using var envelope=JsonDocument.Parse(invalidation.PayloadJson);
        Assert.AreEqual($"courier:miami-locker:{item.Id:D}",envelope.RootElement.GetProperty("audienceRef").GetString());
        using var sequence=JsonDocument.Parse(LockerEvents.SequenceInvalidation(10849).PayloadJson);
        Assert.AreEqual($"courier:sequence:{LockerEvents.SequenceResourceId:D}",sequence.RootElement.GetProperty("audienceRef").GetString());
    }
}
