using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Notificaciones.Api.Data;
using Notificaciones.Api.DTOs;
using Notificaciones.Api.Models;
using Notificaciones.Api.Services;

namespace Notificaciones.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class NotificacionesController : ControllerBase
{
    private readonly NotificacionesDbContext _db;
    private readonly SmtpEmailService _smtp;
    private readonly IConfiguration _config;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<NotificacionesController> _logger;

    public NotificacionesController(
        NotificacionesDbContext db,
        SmtpEmailService smtp,
        IConfiguration config,
        IWebHostEnvironment env,
        ILogger<NotificacionesController> logger)
    {
        _db = db;
        _smtp = smtp;
        _config = config;
        _env = env;
        _logger = logger;
    }

    // Valida la clave interna para que este servicio no quede abierto al público
    private bool EsLlamadaInternaValida()
    {
        var claveEsperada = _config["InternalAuth:ApiKey"];
        if (string.IsNullOrWhiteSpace(claveEsperada))
            return false;

        if (!Request.Headers.TryGetValue("X-Internal-Api-Key", out var claveRecibida))
            return false;

        return string.Equals(claveEsperada, claveRecibida.ToString(), StringComparison.Ordinal);
    }

    [HttpPost("enviar")]
    public async Task<IActionResult> Enviar([FromBody] EnviarCorreoDto dto, CancellationToken ct)
    {
        if (!EsLlamadaInternaValida())
        {
            return Unauthorized(new { mensaje = "No autorizado para consumir el servicio de notificaciones." });
        }

        // Permite probar timeout desde Postman/entorno de desarrollo sin tocar código
        if (_env.IsDevelopment() &&
            Request.Headers.TryGetValue("X-Simular-Demora-Ms", out var demoraStr) &&
            int.TryParse(demoraStr, out var demoraMs) && demoraMs > 0)
        {
            await Task.Delay(demoraMs, ct);
        }

        var registro = new EnvioCorreo
        {
            UsuarioId = dto.UsuarioId,
            Destinatario = dto.Destinatario,
            Asunto = dto.Asunto,
            Tipo = string.IsNullOrWhiteSpace(dto.Tipo) ? "General" : dto.Tipo,
            FechaEnvio = DateTime.UtcNow
        };

        try
        {
            await _smtp.EnviarAsync(dto.Destinatario, dto.Asunto, dto.CuerpoHtml, ct);
            registro.Estado = "Enviado";
            _db.EnviosCorreo.Add(registro);
            await _db.SaveChangesAsync(ct);

            return Ok(new { mensaje = "Correo enviado correctamente.", envioId = registro.Id });
        }
        catch (Exception ex)
        {
            // No guardamos ni registramos el cuerpo del correo para no exponer tokens
            _logger.LogError("Error al enviar correo de tipo {Tipo} a {Destinatario}: {Mensaje}",
                registro.Tipo, registro.Destinatario, ex.Message);

            registro.Estado = "Error";
            registro.DetalleError = ex.Message.Length > 280 ? ex.Message[..280] : ex.Message;
            _db.EnviosCorreo.Add(registro);
            await _db.SaveChangesAsync(CancellationToken.None);

            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { mensaje = "No fue posible enviar el correo en este momento." });
        }
    }

    [HttpGet("historial")]
    public async Task<IActionResult> Historial()
    {
        if (!EsLlamadaInternaValida())
        {
            return Unauthorized(new { mensaje = "No autorizado para consultar el historial de notificaciones." });
        }

        var lista = await _db.EnviosCorreo
            .OrderByDescending(e => e.FechaEnvio)
            .Take(50)
            .ToListAsync();

        return Ok(lista);
    }
}
