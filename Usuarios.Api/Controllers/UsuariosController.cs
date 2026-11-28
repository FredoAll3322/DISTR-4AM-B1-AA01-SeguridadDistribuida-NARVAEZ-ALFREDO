using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Usuarios.Api.Data;
using Usuarios.Api.DTOs;
using Usuarios.Api.Models;

namespace Usuarios.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class UsuariosController : ControllerBase
{
    private readonly UsuariosDbContext _db;
    private readonly IConfiguration _config;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<UsuariosController> _logger;

    public UsuariosController(
        UsuariosDbContext db,
        IConfiguration config,
        IHttpClientFactory httpClientFactory,
        IWebHostEnvironment env,
        ILogger<UsuariosController> logger)
    {
        _db = db;
        _config = config;
        _httpClientFactory = httpClientFactory;
        _env = env;
        _logger = logger;
    }

    private string? ObtenerUsuarioIdDelToken()
    {
        return User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
    }

    private bool EsLlamadaInternaValida()
    {
        var claveEsperada = _config["InternalAuth:ApiKey"];
        if (string.IsNullOrWhiteSpace(claveEsperada))
            return false;

        if (!Request.Headers.TryGetValue("X-Internal-Api-Key", out var claveRecibida))
            return false;

        return string.Equals(claveEsperada, claveRecibida.ToString(), StringComparison.Ordinal);
    }

    // Endpoint interno llamado por Auth.Api durante el registro
    [HttpPost]
    [AllowAnonymous]
    public async Task<IActionResult> CrearPerfil([FromBody] CrearPerfilDto dto, CancellationToken ct)
    {
        if (!EsLlamadaInternaValida())
        {
            return Unauthorized(new { mensaje = "Solo servicios autorizados pueden crear perfiles." });
        }

        if (_env.IsDevelopment() &&
            Request.Headers.TryGetValue("X-Simular-Demora-Ms", out var demoraStr) &&
            int.TryParse(demoraStr, out var demoraMs) && demoraMs > 0)
        {
            await Task.Delay(demoraMs, ct);
        }

        var existe = await _db.Perfiles.AnyAsync(p => p.UsuarioId == dto.UsuarioId, ct);
        if (existe)
        {
            return Conflict(new { mensaje = "El perfil para este usuario ya existe." });
        }

        var perfil = new PerfilUsuario
        {
            UsuarioId = dto.UsuarioId,
            NombreCompleto = dto.NombreCompleto,
            Correo = dto.Correo,
            Telefono = dto.Telefono,
            Ciudad = dto.Ciudad,
            Direccion = dto.Direccion,
            FechaCreacion = DateTime.UtcNow
        };

        _db.Perfiles.Add(perfil);
        await _db.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(ObtenerPorUsuarioId), new { usuarioId = perfil.UsuarioId }, perfil);
    }

    // Consultar perfil propio usando el JWT
    [HttpGet("mi-perfil")]
    [Authorize]
    public async Task<IActionResult> MiPerfil()
    {
        var usuarioId = ObtenerUsuarioIdDelToken();
        if (string.IsNullOrEmpty(usuarioId))
            return Unauthorized(new { mensaje = "Token inválido." });

        var perfil = await _db.Perfiles.FirstOrDefaultAsync(p => p.UsuarioId == usuarioId);
        if (perfil == null)
            return NotFound(new { mensaje = "Perfil no encontrado." });

        return Ok(perfil);
    }

    // Actualizar solo datos permitidos del perfil propio
    [HttpPut("mi-perfil")]
    [Authorize]
    public async Task<IActionResult> ActualizarMiPerfil([FromBody] ActualizarPerfilDto dto)
    {
        var usuarioId = ObtenerUsuarioIdDelToken();
        if (string.IsNullOrEmpty(usuarioId))
            return Unauthorized(new { mensaje = "Token inválido." });

        var perfil = await _db.Perfiles.FirstOrDefaultAsync(p => p.UsuarioId == usuarioId);
        if (perfil == null)
            return NotFound(new { mensaje = "Perfil no encontrado." });

        perfil.NombreCompleto = dto.NombreCompleto;
        perfil.Telefono = dto.Telefono;
        perfil.Ciudad = dto.Ciudad;
        perfil.Direccion = dto.Direccion;
        perfil.FechaActualizacion = DateTime.UtcNow;

        await _db.SaveChangesAsync();

        // Aviso opcional de actualización de perfil sin bloquear la operación si falla
        await IntentarNotificarActualizacionAsync(perfil);

        return Ok(new { mensaje = "Perfil actualizado correctamente.", perfil });
    }

    // Consultar un perfil por UsuarioId: solo el propietario o un Administrador
    [HttpGet("{usuarioId}")]
    [Authorize]
    public async Task<IActionResult> ObtenerPorUsuarioId(string usuarioId)
    {
        var callerId = ObtenerUsuarioIdDelToken();
        var esAdmin = User.IsInRole("Administrador");

        if (!esAdmin && !string.Equals(callerId, usuarioId, StringComparison.Ordinal))
        {
            return Forbid();
        }

        var perfil = await _db.Perfiles.FirstOrDefaultAsync(p => p.UsuarioId == usuarioId);
        if (perfil == null)
            return NotFound(new { mensaje = "Perfil no encontrado." });

        return Ok(perfil);
    }

    // Listar todos los perfiles: exclusivo para Administrador
    [HttpGet]
    [Authorize(Roles = "Administrador")]
    public async Task<IActionResult> ListarTodos()
    {
        var perfiles = await _db.Perfiles
            .OrderByDescending(p => p.FechaCreacion)
            .ToListAsync();

        return Ok(perfiles);
    }

    private async Task IntentarNotificarActualizacionAsync(PerfilUsuario perfil)
    {
        try
        {
            var client = _httpClientFactory.CreateClient("NotificacionesApi");
            var payload = new
            {
                usuarioId = perfil.UsuarioId,
                destinatario = perfil.Correo,
                asunto = "Actualización de perfil - Comercializadora Tech",
                cuerpoHtml = $"<p>Hola {System.Net.WebUtility.HtmlEncode(perfil.NombreCompleto)},</p><p>Te confirmamos que los datos de tu perfil fueron actualizados correctamente.</p>",
                tipo = "PerfilActualizado"
            };

            var respuesta = await client.PostAsJsonAsync("api/notificaciones/enviar", payload);
            if (!respuesta.IsSuccessStatusCode)
            {
                _logger.LogWarning("Notificaciones.Api devolvió {StatusCode} al avisar actualización de perfil.", respuesta.StatusCode);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning("No se pudo enviar el aviso de actualización de perfil: {Mensaje}", ex.Message);
        }
    }
}
