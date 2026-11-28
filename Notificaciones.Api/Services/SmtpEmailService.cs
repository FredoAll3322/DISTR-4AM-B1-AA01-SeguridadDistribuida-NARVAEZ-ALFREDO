using System.Net;
using System.Net.Mail;

namespace Notificaciones.Api.Services;

public class SmtpEmailService
{
    private readonly IConfiguration _config;

    public SmtpEmailService(IConfiguration config)
    {
        _config = config;
    }

    public async Task EnviarAsync(string destinatario, string asunto, string cuerpoHtml, CancellationToken ct = default)
    {
        var host = _config["Smtp:Host"];
        var port = int.TryParse(_config["Smtp:Port"], out var p) ? p : 587;
        var usuario = _config["Smtp:Usuario"];
        var clave = _config["Smtp:Clave"];
        var remitente = _config["Smtp:Remitente"] ?? usuario;
        var nombreRemitente = _config["Smtp:NombreRemitente"] ?? "Comercializadora Tech Ecuador";
        var usarSsl = !bool.TryParse(_config["Smtp:UsarSsl"], out var ssl) || ssl;

        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(usuario) ||
            string.IsNullOrWhiteSpace(clave) || string.IsNullOrWhiteSpace(remitente))
        {
            throw new InvalidOperationException("La configuración SMTP no está completa en User Secrets o variables de entorno.");
        }

        using var mensaje = new MailMessage
        {
            From = new MailAddress(remitente, nombreRemitente),
            Subject = asunto,
            Body = cuerpoHtml,
            IsBodyHtml = true
        };
        mensaje.To.Add(destinatario);

        using var cliente = new SmtpClient(host, port)
        {
            Credentials = new NetworkCredential(usuario, clave),
            EnableSsl = usarSsl
        };

        await cliente.SendMailAsync(mensaje, ct);
    }
}
