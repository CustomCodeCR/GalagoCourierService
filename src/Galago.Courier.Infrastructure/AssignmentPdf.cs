using System.Text;
using Galago.Courier.Application;
using Galago.Courier.Domain;

namespace Galago.Courier.Infrastructure;
public sealed class AssignmentPdf : IAssignmentDocument
{
    private static string Escape(string input) => string.Concat(Encoding.Latin1.GetBytes(input).Select(b =>
        b < 32 || b >= 127 || b == 40 || b == 41 || b == 92 ? "\\" + Convert.ToString(b, 8).PadLeft(3, '0') : ((char)b).ToString()));
    public byte[] Render(MiamiLocker item)
    {
        var lines = new List<string> { "GALAGO COURIER", "Asignación de casillero Miami", "", $"Estimado cliente {item.Name}, buen día.", "¡Ya tienes asignado tu casillero Miami!", "", $"Número de casillero: {item.LockerNumber}", "" };
        if (!string.IsNullOrEmpty(item.SjoAccountNumber)) lines.Add($"Número de cuenta SJO: {item.SjoAccountNumber}");
        lines.AddRange(LockerEvents.AddressLines(item));
        lines.AddRange(["", "Cómo agregar esta dirección en tus compras por Internet:", "Copia cada dato en su campo correspondiente al registrar el envío.", "Gracias por confiar en nuestro servicio de Miami a Costa Rica."]);
        var body = new StringBuilder("BT /F1 12 Tf 50 750 Td 16 TL\n");
        foreach (var line in lines)
        {
            var segments = line.Length == 0 ? new[] { "" } : Enumerable.Range(0, (line.Length+69)/70).Select(i=>line.Substring(i*70,Math.Min(70,line.Length-i*70)));
            foreach(var segment in segments) body.Append($"({Escape(segment)}) Tj T*\n");
        }
        body.Append("ET\n");
        var data = body.ToString();
        var objects = new[] { "<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [3 0 R] /Count 1 >>", "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>", "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>", $"<< /Length {Encoding.ASCII.GetByteCount(data)} >>\nstream\n{data}endstream" };
        using var output = new MemoryStream();
        void Write(string text) => output.Write(Encoding.ASCII.GetBytes(text));
        Write("%PDF-1.4\n"); var offsets = new List<long>{0};
        for (var i=0; i<objects.Length; i++) { offsets.Add(output.Position); Write($"{i+1} 0 obj\n{objects[i]}\nendobj\n"); }
        var xref = output.Position; Write($"xref\n0 {offsets.Count}\n0000000000 65535 f \n");
        foreach(var offset in offsets.Skip(1)) Write($"{offset:D10} 00000 n \n");
        Write($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return output.ToArray();
    }
}
