using System.Diagnostics;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Galago.Courier.Application;
using Galago.Courier.Domain;

namespace Galago.Courier.Infrastructure;

/// <summary>Fill the original branded DOCX and convert it, rather than recreating its layout.</summary>
public sealed class AssignmentPdf : IAssignmentDocument
{
    private const string Template = "Galago.Courier.AssignmentTemplate.docx";
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly Regex Token = new(@"\{\{([A-Z0-9_]+)\}\}", RegexOptions.CultureInvariant);
    private static readonly SemaphoreSlim RenderSlots = new(2, 2);

    public byte[] Render(MiamiLocker item)
    {
        if (!RenderSlots.Wait(TimeSpan.FromSeconds(30)))
            throw new TimeoutException("Assignment document renderer is busy.");
        DirectoryInfo? work = null;
        try
        {
            work = Directory.CreateTempSubdirectory("courier-assignment-");
            var input = Path.Combine(work.FullName, "assignment.docx");
            var output = Path.Combine(work.FullName, "assignment.pdf");
            File.WriteAllBytes(input, Populate(item));
            var profile = new Uri(Path.Combine(work.FullName, "profile") + Path.DirectorySeparatorChar).AbsoluteUri;
            var info = new ProcessStartInfo
            {
                FileName = "libreoffice", UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            foreach (var arg in new[] { "-env:UserInstallation=" + profile, "--headless", "--nologo",
                "--nodefault", "--norestore", "--convert-to", "pdf:writer_pdf_Export",
                "--outdir", work.FullName, input })
                info.ArgumentList.Add(arg);
            using var process = Process.Start(info) ?? throw new InvalidOperationException("Assignment PDF converter could not start.");
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(30000))
            {
                try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                process.WaitForExit(5000);
                throw new TimeoutException("Assignment PDF conversion timed out.");
            }
            // Do not include converter output or customer data in exception messages.
            if (process.ExitCode != 0 || !File.Exists(output))
                throw new InvalidOperationException("Assignment PDF conversion failed.");
            _ = stdout.GetAwaiter().GetResult();
            _ = stderr.GetAwaiter().GetResult();
            var bytes = File.ReadAllBytes(output);
            if (bytes.Length < 5 || !bytes.AsSpan(0, 5).SequenceEqual("%PDF-"u8))
                throw new InvalidOperationException("Assignment converter returned an invalid document.");
            return bytes;
        }
        finally
        {
            try { if (work is not null) work.Delete(recursive: true); }
            finally { RenderSlots.Release(); }
        }
    }

    private static byte[] Populate(MiamiLocker item)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["NAME"] = item.Name, ["CF"] = item.LockerNumber, ["FULL_NAME"] = item.LockerNumber + " " + item.Name,
            ["ADDRESS1"] = item.Address1USA, ["ADDRESS2"] = LockerEvents.ShippingAddress2(item),
            ["CITY"] = item.CityUSA, ["STATE"] = item.StateUSA, ["POSTAL"] = item.PostalCodeUSA,
            ["PHONE"] = item.PhoneUSA
        };
        using var source = typeof(AssignmentPdf).Assembly.GetManifestResourceStream(Template)
            ?? throw new InvalidOperationException("Assignment DOCX template is missing.");
        using var buffer = new MemoryStream();
        source.CopyTo(buffer);
        buffer.Position = 0;
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = zip.GetEntry("word/document.xml") ?? throw new InvalidOperationException("Invalid assignment template.");
            XDocument document;
            using (var xml = entry.Open()) document = XDocument.Load(xml, LoadOptions.PreserveWhitespace);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var text in document.Descendants(W + "t"))
            {
                var original = text.Value;
                text.Value = Token.Replace(original, match =>
                {
                    var key = match.Groups[1].Value;
                    if (!values.TryGetValue(key, out var value))
                        throw new InvalidOperationException("Unknown assignment template field.");
                    seen.Add(key);
                    return value;
                });
                // A form textbox is fixed-width. Reduce unusually long entries instead of clipping.
                if (original != text.Value && text.Ancestors(W + "txbxContent").Any())
                {
                    var props = text.Parent?.Element(W + "rPr");
                    var size = props?.Element(W + "sz");
                    if (int.TryParse((string?)size?.Attribute(W + "val"), out var initial))
                    {
                        var fitted = Math.Max(4, Math.Min(initial, 640 / Math.Max(1, text.Value.Length)));
                        foreach (var element in props!.Elements().Where(e => e.Name == W + "sz" || e.Name == W + "szCs"))
                            element.SetAttributeValue(W + "val", fitted);
                    }
                }
            }
            if (!values.Keys.All(seen.Contains))
                throw new InvalidOperationException("Assignment template is missing required fields.");
            entry.Delete();
            using var target = zip.CreateEntry("word/document.xml", CompressionLevel.Optimal).Open();
            document.Save(target, SaveOptions.DisableFormatting);
        }
        return buffer.ToArray();
    }
}
