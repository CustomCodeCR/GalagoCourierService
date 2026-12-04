using System.IO.Compression;
using System.Text;
using Galago.Courier.Application;
using Galago.Courier.Domain;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Galago.Courier.UnitTests;
[TestClass]
public class HistoricalExcelTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ParsesVisibleHistoricalSheetPreservingCodesAndSeparatingConflicts(bool normalized)
    {
        using var stream=new MemoryStream();
        using(var zip=new ZipArchive(stream,ZipArchiveMode.Create,true))
        {
            void Add(string name,string content)
            {
                using var writer=new StreamWriter(zip.CreateEntry(name).Open(),Encoding.UTF8);
                if(normalized && name=="xl/worksheets/sheet2.xml")
                    content=content.Replace("Nombre de cuenta","Nombre normalizado")
                        .Replace("Código 1","Código CF")
                        .Replace("Número de centralita","Teléfono")
                        .Replace("Identificacion Ident","Identificación");
                writer.Write(content);
            }
            Add("xl/workbook.xml","""
                <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets>
                <sheet name="metadata" state="veryHidden" sheetId="1" r:id="meta"/><sheet name="Casilleros" sheetId="2" r:id="data"/>
                </sheets></workbook>
                """);
            Add("xl/_rels/workbook.xml.rels","""
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="meta" Target="/xl/worksheets/sheet.xml"/><Relationship Id="data" Target="/xl/worksheets/sheet2.xml"/></Relationships>
                """);
            Add("xl/worksheets/sheet2.xml","""
                <worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>
                <row><c r="D1" t="inlineStr"><is><t>Nombre de cuenta</t></is></c><c r="E1" t="inlineStr"><is><t>Compañia</t></is></c><c r="F1" t="inlineStr"><is><t>Código 1</t></is></c><c r="G1" t="inlineStr"><is><t>Número de centralita</t></is></c><c r="H1" t="inlineStr"><is><t>Correo electrónico</t></is></c><c r="I1" t="inlineStr"><is><t>Identificacion Ident</t></is></c></row>
                <row><c r="D2" t="inlineStr"><is><t>María Peña</t></is></c><c r="F2" t="inlineStr"><is><t>cf00042</t></is></c></row>
                <row><c r="D3" t="inlineStr"><is><t>José</t></is></c><c r="F3" t="inlineStr"><is><t>CF42</t></is></c><c r="I3" t="inlineStr"><is><t>1-2345-6789</t></is></c><c r="H3" t="inlineStr"><is><t>test@example.invalid</t></is></c><c r="G3" t="inlineStr"><is><t>87001234</t></is></c></row>
                <row><c r="D4" t="inlineStr"><is><t>One</t></is></c><c r="F4" t="inlineStr"><is><t>CF77</t></is></c></row>
                <row><c r="D5" t="inlineStr"><is><t>Two</t></is></c><c r="F5" t="inlineStr"><is><t>cf77</t></is></c></row>
                <row><c r="D6" t="inlineStr"><is><t>No code</t></is></c><c r="F6" t="inlineStr"><is><t>OTHER</t></is></c></row>
                <row><c r="D7" t="inlineStr"><is><t>Zero</t></is></c><c r="F7" t="inlineStr"><is><t>CF00000</t></is></c></row>
                </sheetData></worksheet>
                """);
        }
        var parsed=HistoricalExcel.Parse(Convert.ToBase64String(stream.ToArray()));
        Assert.AreEqual(6,parsed.Preview.TotalRows);
        Assert.AreEqual(2,parsed.Preview.Eligible);
        Assert.AreEqual(1,parsed.Preview.WithoutCf);
        Assert.AreEqual(1,parsed.Preview.InvalidCf);
        Assert.AreEqual(2,parsed.Preview.DuplicateRows);
        CollectionAssert.AreEqual(new[]{"CF77"},parsed.Preview.DuplicateCodes.ToArray());
        Assert.AreEqual(1,parsed.Preview.WithValidIdentification);
        Assert.AreEqual(1,parsed.Preview.WithoutIdentification);
        Assert.AreEqual(42L,parsed.Preview.HighestNumber);
        var first=parsed.Rows.Single(x=>x.LockerNumber=="CF00042");
        var item=new MiamiLocker{HistoricalCode=first.LockerNumber,Number=42};
        LockerRules.Apply(item,first.Data);LockerRules.QueueHacienda(item);
        Assert.AreEqual("MARÍA PEÑA",item.Name);
        Assert.AreEqual("",item.Identification);
        Assert.AreEqual("",item.Email);
        Assert.AreEqual("SJO609340",item.SjoAccountNumber);
        Assert.AreEqual("notRequested",item.HaciendaStatus);
        Assert.IsFalse(LockerRules.CanNotify(item));
        var second=parsed.Rows.Single(x=>x.LockerNumber=="CF42");
        LockerRules.Apply(item,second.Data);LockerRules.QueueHacienda(item);
        Assert.AreEqual("123456789",item.Identification);
        Assert.AreEqual("test@example.invalid",item.Email);
        Assert.AreEqual("87001234",item.Phone);
        Assert.AreEqual("pending",item.HaciendaStatus);
        Assert.IsNotNull(item.HaciendaNextAttemptAtUtc);
    }
}
