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
    { Assert.AreEqual("123456789", LockerRules.NormalizeIdentification("1-2345-6789")); Assert.AreEqual("MIA000042", MiamiLocker.FormatNumber(42)); }
    [TestMethod] public void PdfAndEmailContainAssignment()
    {
        var item = new MiamiLocker { Id=Guid.NewGuid(), Number=42, Name="Cliente de prueba", Email="test@example.invalid", Address1USA="Test street", Address2USA="Suite 1", PostalCodeUSA="33182", PhoneUSA="555-0100" };
        var pdf = new AssignmentPdf();
        var body = Encoding.ASCII.GetString(pdf.Render(item));
        Assert.IsTrue(body.StartsWith("%PDF-1.4")); Assert.IsTrue(body.Contains("MIA000042"));
        var operation=Guid.NewGuid(); var e=new LockerEvents(pdf).Email(item,operation);
        using var json=JsonDocument.Parse(e.PayloadJson);
        Assert.AreEqual(operation,e.Id); Assert.AreEqual("Email",json.RootElement.GetProperty("channel").GetString());
        Assert.AreEqual("application/pdf",json.RootElement.GetProperty("attachments")[0].GetProperty("contentType").GetString());
        Assert.IsFalse(LockerEvents.Invalidation(item).PayloadJson.Contains(item.Email));
    }
}
