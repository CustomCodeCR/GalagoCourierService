using System.Net;
using System.Text.RegularExpressions;
using Galago.Courier.Domain;

namespace Galago.Courier.Application;

/// <summary>Customer-facing, email-client-safe CargaloTodo assignment layout.</summary>
public static class AssignmentEmail
{
    // Encode braces too: the downstream Notifications renderer recognizes double-brace tokens.
    private static string E(string? value) => WebUtility.HtmlEncode(value ?? "")
        .Replace("{", "&#123;", StringComparison.Ordinal).Replace("}", "&#125;", StringComparison.Ordinal);

    private static string Row(string label, string value) =>
        $"<tr><td width=\"38%\" style=\"padding:10px 12px;background:#fafafa;border-bottom:1px solid #e4e4e7;color:#555;font-weight:bold;vertical-align:top;\">{E(label)}</td><td style=\"padding:10px 12px;border-bottom:1px solid #e4e4e7;vertical-align:top;overflow-wrap:anywhere;word-break:break-word;\">{E(value)}</td></tr>";

    public static string Render(MiamiLocker item, bool isTest = false)
    {
        var rows = string.Concat(
            Row("Nombre completo / Full name", item.LockerNumber + " " + item.Name),
            Row("Dirección 1 / Address line 1", item.Address1USA),
            Row("Dirección 2 / Address line 2", LockerEvents.ShippingAddress2(item)),
            Row("Ciudad / City", item.CityUSA),
            Row("Estado / State", item.StateUSA),
            Row("Código postal / ZIP code", item.PostalCodeUSA),
            Row("País / Country", "United States"),
            Row("Teléfono / Phone", item.PhoneUSA),
            Row("Correo / Email", "info@cargalotodousa.com"));
        return Regex.Replace(Template, @"\[\[(NAME|CF|ROWS|TEST_NOTICE)\]\]", match => match.Groups[1].Value switch
        {
            "TEST_NOTICE" => isTest ? "<p style=\"padding:12px;border:2px solid #a90e19;color:#a90e19;font-weight:bold;\">PRUEBA INTERNA — No es una asignación válida. No utilices este código ni esta dirección para realizar compras.</p>" : "",
            "NAME" => E(item.Name), "CF" => E(item.LockerNumber), "ROWS" => rows,
            _ => throw new InvalidOperationException("Invalid assignment email token.")
        });
    }

    private const string Template = """
        <!DOCTYPE html>
        <html lang="es">
        <head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Tu casillero Miami está listo</title></head>
        <body style="margin:0;padding:0;background:#f4f4f5;color:#242424;font-family:Arial,Helvetica,sans-serif;">
        <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="background:#f4f4f5;"><tr><td align="center" style="padding:24px 10px;">
        <table role="presentation" width="600" cellspacing="0" cellpadding="0" style="width:100%;max-width:600px;background:#ffffff;border:1px solid #e4e4e7;">
        <tr><td style="background:#a90e19;padding:22px 26px;color:#ffffff;"><div style="font-size:27px;font-weight:bold;letter-spacing:-0.8px;">CargaloTodo <span style="font-size:14px;letter-spacing:1px;">USA</span></div><div style="font-size:12px;margin-top:7px;">MIAMI · COSTA RICA</div></td></tr>
        <tr><td style="padding:26px;">
        [[TEST_NOTICE]]
        <div style="font-size:11px;font-weight:bold;letter-spacing:1.3px;color:#a90e19;">CONFIRMACIÓN DE ASIGNACIÓN</div>
        <h1 style="font-size:25px;line-height:32px;margin:10px 0 16px;color:#202020;">¡Tu casillero Miami está listo!</h1>
        <p style="font-size:15px;line-height:23px;margin:0 0 12px;">Hola, <strong>[[NAME]]</strong>:</p>
        <p style="font-size:14px;line-height:22px;margin:0 0 20px;">Gracias por elegir CargaloTodo. Ya puedes utilizar tu casillero para realizar compras en Estados Unidos y recibir tus paquetes en Costa Rica.</p>
        <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="background:#fff3f3;border:1px solid #f0d0d3;"><tr><td style="padding:18px;text-align:center;"><div style="font-size:12px;font-weight:bold;letter-spacing:1px;color:#8b111b;">TU NÚMERO DE CASILLERO</div><div style="font-size:31px;font-weight:bold;color:#a90e19;margin-top:5px;overflow-wrap:anywhere;">[[CF]]</div><div style="font-size:12px;color:#555;margin-top:7px;">Inclúyelo antes de tu nombre en cada compra.</div></td></tr></table>
        <h2 style="font-size:18px;margin:25px 0 8px;color:#242424;">Tu dirección de envío en Miami</h2>
        <p style="font-size:13px;line-height:20px;margin:0 0 12px;color:#555;">Copia los datos tal como aparecen a continuación en el formulario de envío de tu tienda en línea.</p>
        <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="border:1px solid #e4e4e7;border-collapse:collapse;font-size:13px;line-height:19px;">
        [[ROWS]]
        </table>
        <h2 style="font-size:17px;margin:24px 0 9px;color:#242424;">Antes de finalizar tu compra</h2>
        <p style="font-size:14px;line-height:22px;margin:0 0 16px;">Verifica el código CF, la dirección y el teléfono de Miami. Guarda el número de rastreo de tu compra para facilitar el seguimiento de tus paquetes.</p>
        <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="background:#f5f5f5;border:1px solid #e4e4e7;"><tr><td style="padding:14px;"><div style="font-size:13px;font-weight:bold;color:#242424;">DOCUMENTO ADJUNTO</div><div style="font-size:14px;line-height:21px;margin-top:5px;color:#a90e19;font-weight:bold;overflow-wrap:anywhere;">Asignacion-[[CF]].pdf</div><div style="font-size:12px;color:#555;line-height:18px;margin-top:4px;">Conserva tu confirmación de asignación para futuras compras.</div></td></tr></table>
        <p style="font-size:14px;line-height:22px;margin:24px 0 12px;">¿Tienes alguna consulta? Estamos para ayudarte.</p>
        <table role="presentation" cellspacing="0" cellpadding="0"><tr><td bgcolor="#a90e19" style="border-radius:5px;"><a href="https://wa.me/50670068909" style="display:inline-block;padding:13px 18px;color:#ffffff;text-decoration:none;font-size:14px;font-weight:bold;">Escríbenos por WhatsApp</a></td></tr></table>
        <p style="font-size:13px;line-height:21px;margin:12px 0 0;">+506 7006-8909 · <a href="mailto:info@cargalotodousa.com" style="color:#a90e19;">info@cargalotodousa.com</a></p>
        <p style="font-size:14px;line-height:22px;margin:24px 0 0;">Saludos cordiales,<br><strong>Equipo CargaloTodo</strong></p>
        </td></tr><tr><td style="padding:17px 26px;background:#262626;color:#ffffff;font-size:12px;line-height:18px;">CargaloTodo USA · Logística de Miami a Costa Rica<br><span style="color:#cccccc;">Confirmación de asignación de casillero.</span></td></tr>
        </table></td></tr></table></body></html>
        """;
}
