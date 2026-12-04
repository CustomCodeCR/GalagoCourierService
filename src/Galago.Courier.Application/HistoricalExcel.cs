using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Galago.Courier.Contracts;
using Galago.Courier.Domain;

namespace Galago.Courier.Application;

public sealed record ParsedHistoricalExcel(IReadOnlyList<ImportLockerRow> Rows, HistoricalExcelPreview Preview);

public static class HistoricalExcel
{
    private static readonly XNamespace Main="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace DocumentRelations="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace PackageRelations="http://schemas.openxmlformats.org/package/2006/relationships";
    private const int MaxBytes=8*1024*1024, MaxRows=25000;
    private const long MaxXml=64L*1024*1024;

    public static ParsedHistoricalExcel Parse(string base64)
    {
        try
        {
            if(string.IsNullOrWhiteSpace(base64)||base64.Length>(MaxBytes+2)/3*4) throw new ArgumentException("Excel demasiado grande (máximo 8 MB).");
            var bytes=Convert.FromBase64String(base64);
            if(bytes.Length>MaxBytes) throw new ArgumentException("Excel demasiado grande.");
            using var stream=new MemoryStream(bytes,false);
            using var zip=new ZipArchive(stream,ZipArchiveMode.Read);
            if(zip.Entries.Count>500||zip.Entries.Any(e=>e.Length>MaxXml)||zip.Entries.Sum(e=>e.Length)>128L*1024*1024)
                throw new ArgumentException("Excel excede los límites de descompresión.");
            var workbook=Read(zip,"xl/workbook.xml");
            var relations=Read(zip,"xl/_rels/workbook.xml.rels");
            string[] shared=zip.GetEntry("xl/sharedStrings.xml") is null ? [] :
                Read(zip,"xl/sharedStrings.xml").Descendants(Main+"si").Select(Text).ToArray();
            foreach(var sheet in workbook.Descendants(Main+"sheet").Where(x=>(string?)x.Attribute("state") is not ("hidden" or "veryHidden")))
            {
                var id=(string?)sheet.Attribute(DocumentRelations+"id");
                var relation=relations.Descendants(PackageRelations+"Relationship").SingleOrDefault(x=>(string?)x.Attribute("Id")==id);
                if(relation is null||(string?)relation.Attribute("TargetMode")=="External") continue;
                var target=(string?)relation.Attribute("Target");
                if(target is null) continue;
                var path=target.StartsWith('/')?target.TrimStart('/'):"xl/"+target;
                if(!path.StartsWith("xl/worksheets/",StringComparison.Ordinal)||path.Contains("..",StringComparison.Ordinal)||!path.EndsWith(".xml",StringComparison.OrdinalIgnoreCase)) continue;
                var rows=Read(zip,path).Descendants(Main+"row").Take(MaxRows+22).ToArray();
                for(int i=0;i<Math.Min(20,rows.Length);i++)
                {
                    var header=Cells(rows[i],shared).ToDictionary(x=>x.Key,x=>Key(x.Value),StringComparer.Ordinal);
                    string? Find(params string[] keys)
                    {
                        foreach(var key in keys)
                        {
                            var matches=header.Where(x=>x.Value==key).Select(x=>x.Key).ToArray();
                            if(matches.Length>1) throw new ArgumentException("El Excel tiene columnas duplicadas para el mismo campo.");
                            if(matches.Length==1) return matches[0];
                        }
                        return null;
                    }
                    var code=Find("codigocf","codigo1","codigocasillero","casillero","lockernumber","codigo");
                    var name=Find("nombrenormalizado","nombredecuenta","nombrecompleto","nombre","name");
                    if(code is null||name is null) continue;
                    if(rows.Length-i-1>MaxRows) throw new ArgumentException("El Excel supera 25.000 filas.");
                    var idColumn=Find("identificacion","identificacionident","cedula","identification");
                    var email=Find("correoelectronico","correo","email");
                    var phone=Find("telefono","numerodecentralita","telefonoprincipal","phone");
                    var company=Find("compania","empresa","company");
                    return ParseRows(rows.Skip(i+1),shared,code,name,idColumn,email,phone,company);
                }
            }
            throw new ArgumentException("No se encontró una hoja visible con las columnas de código CF y nombre. Se admite Código CF / Nombre normalizado o Código 1 / Nombre de cuenta.");
        }
        catch(Exception ex) when(ex is InvalidDataException or FormatException or XmlException or OverflowException)
        { throw new ArgumentException("El archivo no es un XLSX válido.",ex); }
    }
    private static XDocument Read(ZipArchive zip,string path)
    {
        var entry=zip.GetEntry(path)??throw new InvalidDataException("Parte del Excel ausente.");
        using var stream=entry.Open();
        using var reader=XmlReader.Create(stream,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=MaxXml});
        return XDocument.Load(reader);
    }
    private static string Text(XElement cell)=>string.Concat(cell.Descendants(Main+"t").Select(x=>x.Value));
    private static string Key(string value)=>new string(value.Normalize(NormalizationForm.FormD).Where(c=>CharUnicodeInfo.GetUnicodeCategory(c)!=UnicodeCategory.NonSpacingMark&&char.IsLetterOrDigit(c)).Select(char.ToLowerInvariant).ToArray());
    private static Dictionary<string,string> Cells(XElement row,string[] shared)
    {
        var result=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var cell in row.Elements(Main+"c"))
        {
            var reference=(string?)cell.Attribute("r")??"";
            var column=new string(reference.TakeWhile(char.IsAsciiLetter).ToArray()).ToUpperInvariant();
            if(column.Length==0) continue;
            var value=cell.Element(Main+"v")?.Value??"";
            var type=(string?)cell.Attribute("t");
            if(type=="inlineStr") value=Text(cell);
            else if(type=="s")
            {
                if(!int.TryParse(value,out var index)||index<0||index>=shared.Length)throw new InvalidDataException("Referencia de texto inválida.");
                value=shared[index];
            }
            if(cell.Element(Main+"f") is not null) value=""; // Never evaluate formulas or trust cached formula data for historical identities.
            result[column]=value.Trim();
        }
        return result;
    }
    private static ParsedHistoricalExcel ParseRows(IEnumerable<XElement> source,string[] shared,string codeColumn,string nameColumn,string? idColumn,string? emailColumn,string? phoneColumn,string? companyColumn)
    {
        int total=0,without=0,invalidCf=0,invalidRows=0;
        var candidates=new Dictionary<string,List<ImportLockerRow>>(StringComparer.Ordinal);
        foreach(var element in source)
        {
            var values=Cells(element,shared);
            if(values.Values.All(string.IsNullOrWhiteSpace))continue;
            total++;
            string Get(string? column)=>column is null?"":values.GetValueOrDefault(column,"");
            var raw=Get(codeColumn);
            if(!Regex.IsMatch(raw,@"\ACF[0-9]+\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)){without++;continue;}
            if(!LockerRules.TryParseHistoricalCode(raw,out var code,out _)){invalidCf++;continue;}
            var executive=Get(companyColumn);
            if(string.IsNullOrWhiteSpace(executive))executive="Cargalo Todo";
            var data=LockerRules.WithCreateDefaults(new LockerRequest(Get(idColumn),executive,Get(nameColumn),Get(emailColumn),Get(phoneColumn),null!,null!,null!,null!));
            if(!candidates.TryGetValue(code,out var list)) candidates[code]=list=[];
            list.Add(new ImportLockerRow(code,data));
        }
        var duplicates=candidates.Where(x=>x.Value.Count>1).OrderBy(x=>x.Key,StringComparer.Ordinal).ToArray();
        var rows=new List<ImportLockerRow>();
        foreach(var entry in candidates.Where(x=>x.Value.Count==1))
        {
            var row=entry.Value[0];
            try{LockerRules.Apply(new MiamiLocker{HistoricalCode=row.LockerNumber},row.Data);}
            catch(ArgumentException){invalidRows++;continue;}
            rows.Add(row);
        }
        var withId=rows.Count(x=>LockerRules.TryNormalizeIdentification(x.Data.Identification,out _));
        var noId=rows.Count(x=>string.IsNullOrWhiteSpace(x.Data.Identification));
        var max=rows.Select(x=>{LockerRules.TryParseHistoricalCode(x.LockerNumber,out _,out var n);return n;}).DefaultIfEmpty(0).Max();
        return new ParsedHistoricalExcel(rows,new HistoricalExcelPreview(total,without,invalidCf,duplicates.Sum(x=>x.Value.Count),
            duplicates.Select(x=>x.Key).ToArray(),invalidRows,rows.Count,withId,noId,rows.Count-withId-noId,
            rows.Count(x=>string.IsNullOrWhiteSpace(x.Data.Email)),rows.Count(x=>string.IsNullOrWhiteSpace(x.Data.Phone)),max));
    }
}
