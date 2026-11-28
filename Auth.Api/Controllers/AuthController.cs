using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Auth.Api.DTOs;
using Auth.Api.Models;
using Auth.Api.Services;
using Google.Apis.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Auth.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly UserManager<UsuarioApp> _userManager;
    private readonly SignInManager<UsuarioApp> _signInManager;
    private readonly JwtService _jwtService;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _config;
    private readonly ILogger<AuthController> _logger;

    public AuthController(
        UserManager<UsuarioApp> userManager,
        SignInManager<UsuarioApp> signInManager,
        JwtService jwtService,
        IHttpClientFactory httpClientFactory,
        IConfiguration config,
        ILogger<AuthController> logger)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _jwtService = jwtService;
        _httpClientFactory = httpClientFactory;
        _config = config;
        _logger = logger;
    }

    // 1. Registro distribuido: Auth.Api -> Usuarios.Api (perfil) -> Notificaciones.Api (bienvenida)
    [HttpPost("registro")]
    public async Task<IActionResult> Registro([FromBody] RegistroDto dto, CancellationToken ct)
    {
        var existente = await _userManager.FindByEmailAsync(dto.Correo);
        if (existente != null)
        {
            return Conflict(new { mensaje = "Ya existe una cuenta registrada con ese correo." });
        }

        var usuario = new UsuarioApp
        {
            UserName = dto.Correo,
            Email = dto.Correo,
            NombreCompleto = dto.NombreCompleto,
            Activo = true,
            FechaRegistro = DateTime.UtcNow
        };

        var resultado = await _userManager.CreateAsync(usuario, dto.Contrasena);
        if (!resultado.Succeeded)
        {
            return BadRequest(new
            {
                mensaje = "No se pudo crear la cuenta.",
                errores = resultado.Errors.Select(e => e.Description)
            });
        }

        await _userManager.AddToRoleAsync(usuario, "Cliente");

        // Paso 2: Crear perfil obligatorio en Usuarios.Api mediante IHttpClientFactory
        var (perfilOk, statusError, mensajeError) = await CrearPerfilEnUsuariosApiAsync(
            usuario.Id, dto.NombreCompleto, dto.Correo, dto.Telefono, dto.Ciudad, dto.Direccion, ct);

        if (!perfilOk)
        {
            // Compensación: si falla Usuarios.Api, eliminamos la cuenta creada para evitar datos inconsistentes
            await _userManager.DeleteAsync(usuario);
            return StatusCode(statusError, new { mensaje = mensajeError });
        }

        // Paso 3: Enviar correo de bienvenida (si falla Notificaciones.Api, no se revierte el registro)
        await IntentarEnviarCorreoAsync(
            usuario.Id,
            dto.Correo,
            "Bienvenido a Comercializadora Tech Ecuador",
            $"<h2>¡Bienvenido, {HtmlEncoder.Default.Encode(dto.NombreCompleto)}!</h2><p>Tu cuenta ha sido registrada exitosamente con el rol Cliente.</p>",
            "Bienvenida");

        return StatusCode(StatusCodes.Status201Created, new
        {
            mensaje = "Usuario registrado correctamente.",
            usuarioId = usuario.Id,
            rol = "Cliente"
        });
    }

    // 2. Inicio de sesión local con emisión de JWT
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginDto dto)
    {
        var usuario = await _userManager.FindByEmailAsync(dto.Correo);
        if (usuario == null)
        {
            return Unauthorized(new { mensaje = "Credenciales inválidas." });
        }

        if (!usuario.Activo)
        {
            return Unauthorized(new { mensaje = "La cuenta se encuentra deshabilitada." });
        }

        var resultado = await _signInManager.CheckPasswordSignInAsync(usuario, dto.Contrasena, lockoutOnFailure: true);

        if (resultado.IsLockedOut)
        {
            return StatusCode(StatusCodes.Status423Locked, new
            {
                mensaje = "Cuenta bloqueada temporalmente por múltiples intentos fallidos. Intenta más tarde."
            });
        }

        if (!resultado.Succeeded)
        {
            return Unauthorized(new { mensaje = "Credenciales inválidas." });
        }

        var roles = await _userManager.GetRolesAsync(usuario);
        var token = _jwtService.GenerarToken(usuario, roles);

        return Ok(new
        {
            token,
            usuarioId = usuario.Id,
            nombre = usuario.NombreCompleto,
            correo = usuario.Email,
            roles
        });
    }

    // 3. Solicitud de recuperación de contraseña (respuesta genérica)
    [HttpPost("olvide-contrasena")]
    public async Task<IActionResult> OlvideContrasena([FromBody] OlvideContrasenaDto dto)
    {
        const string respuestaGenerica = "Si el correo se encuentra registrado, recibirás un enlace para restablecer tu contraseña.";

        var usuario = await _userManager.FindByEmailAsync(dto.Correo);
        if (usuario == null || !usuario.Activo)
        {
            return Ok(new { mensaje = respuestaGenerica });
        }

        var token = await _userManager.GeneratePasswordResetTokenAsync(usuario);
        var baseUrl = $"{Request.Scheme}://{Request.Host}";
        var enlace = $"{baseUrl}/restablecer.html?email={Uri.EscapeDataString(usuario.Email!)}&token={Uri.EscapeDataString(token)}";

        var cuerpo = $"""
            <h3>Recuperación de contraseña</h3>
            <p>Hola {HtmlEncoder.Default.Encode(usuario.NombreCompleto)},</p>
            <p>Has solicitado restablecer tu contraseña. Haz clic en el siguiente enlace (válido por tiempo limitado):</p>
            <p><a href="{enlace}">Restablecer mi contraseña</a></p>
            <p>Si no realizaste esta solicitud, puedes ignorar este mensaje.</p>
            """;

        var enviado = await IntentarEnviarCorreoAsync(
            usuario.Id,
            usuario.Email!,
            "Recuperación de contraseña - Comercializadora Tech",
            cuerpo,
            "Recuperacion");

        if (!enviado)
        {
            // No exponemos el token ni el enlace; devolvemos fallo controlado
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                mensaje = "No fue posible procesar el envío del correo en este momento. Intenta nuevamente más tarde."
            });
        }

        return Ok(new { mensaje = respuestaGenerica });
    }

    // 4. Restablecimiento efectivo con token de un solo uso
    [HttpPost("restablecer-contrasena")]
    public async Task<IActionResult> RestablecerContrasena([FromBody] RestablecerContrasenaDto dto)
    {
        var usuario = await _userManager.FindByEmailAsync(dto.Correo);
        if (usuario == null)
        {
            return BadRequest(new { mensaje = "No se pudo restablecer la contraseña. Verifica el enlace o solicita uno nuevo." });
        }

        var resultado = await _userManager.ResetPasswordAsync(usuario, dto.Token, dto.NuevaContrasena);
        if (!resultado.Succeeded)
        {
            return BadRequest(new
            {
                mensaje = "El token es inválido, ha expirado o ya fue utilizado.",
                errores = resultado.Errors.Select(e => e.Description)
            });
        }

        return Ok(new { mensaje = "Contraseña restablecida correctamente. Ya puedes iniciar sesión." });
    }

    // 5. Cambio de contraseña estando autenticado
    [HttpPost("cambiar-contrasena")]
    [Authorize]
    public async Task<IActionResult> CambiarContrasena([FromBody] CambiarContrasenaDto dto)
    {
        var usuarioId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(usuarioId))
            return Unauthorized();

        var usuario = await _userManager.FindByIdAsync(usuarioId);
        if (usuario == null)
            return NotFound(new { mensaje = "Usuario no encontrado." });

        var resultado = await _userManager.ChangePasswordAsync(usuario, dto.ContrasenaActual, dto.NuevaContrasena);
        if (!resultado.Succeeded)
        {
            return BadRequest(new
            {
                mensaje = "No se pudo cambiar la contraseña. Verifica tu contraseña actual.",
                errores = resultado.Errors.Select(e => e.Description)
            });
        }

        return Ok(new { mensaje = "Contraseña actualizada correctamente." });
    }

    // 6a. Inicio de sesión con Google (OpenID Connect desde navegador)
    [HttpGet("google-login")]
    public IActionResult GoogleLogin()
    {
        var clientId = _config["Authentication:Google:ClientId"];
        if (string.IsNullOrWhiteSpace(clientId))
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { mensaje = "La autenticación con Google no está configurada en User Secrets." });
        }

        var props = new AuthenticationProperties
        {
            RedirectUri = Url.Action(nameof(GoogleCallback))
        };

        return Challenge(props, OpenIdConnectDefaults.AuthenticationScheme);
    }

    [HttpGet("google-callback")]
    public async Task<IActionResult> GoogleCallback()
    {
        var authResult = await HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        if (!authResult.Succeeded || authResult.Principal == null)
        {
            return Redirect("/index.html?error=autenticacion_google_fallida");
        }

        var sub = authResult.Principal.FindFirstValue(ClaimTypes.NameIdentifier)
                  ?? authResult.Principal.FindFirstValue("sub");
        var email = authResult.Principal.FindFirstValue(ClaimTypes.Email)
                    ?? authResult.Principal.FindFirstValue("email");
        var nombre = authResult.Principal.FindFirstValue(ClaimTypes.Name)
                     ?? authResult.Principal.FindFirstValue("name")
                     ?? email;
        var emailVerified = authResult.Principal.FindFirstValue("email_verified");

        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

        if (string.IsNullOrWhiteSpace(sub) || string.IsNullOrWhiteSpace(email))
        {
            return Redirect("/index.html?error=datos_google_incompletos");
        }

        if (emailVerified != null && !string.Equals(emailVerified, "true", StringComparison.OrdinalIgnoreCase))
        {
            return Redirect("/index.html?error=correo_google_no_verificado");
        }

        var (ok, token, errorCodigo) = await ProcesarUsuarioGoogleAsync(sub, email, nombre ?? email);
        if (!ok)
        {
            return Redirect($"/index.html?error={errorCodigo}");
        }

        return Redirect($"/index.html?token={Uri.EscapeDataString(token!)}");
    }

    // 6b. Validación directa de Google ID Token (útil para pruebas de API / rechazo de token inválido)
    [HttpPost("google-token")]
    public async Task<IActionResult> GoogleToken([FromBody] GoogleTokenDto dto)
    {
        var googleClientId = _config["Authentication:Google:ClientId"];
        if (string.IsNullOrWhiteSpace(googleClientId))
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { mensaje = "Google ClientId no está configurado." });
        }

        GoogleJsonWebSignature.Payload payload;
        try
        {
            var settings = new GoogleJsonWebSignature.ValidationSettings
            {
                Audience = new[] { googleClientId }
            };
            payload = await GoogleJsonWebSignature.ValidateAsync(dto.IdToken, settings);
        }
        catch (Exception)
        {
            return Unauthorized(new { mensaje = "El ID token de Google es inválido o ha expirado." });
        }

        if (!payload.EmailVerified)
        {
            return Unauthorized(new { mensaje = "El correo de la cuenta Google no está verificado." });
        }

        var (ok, token, errorCodigo) = await ProcesarUsuarioGoogleAsync(
            payload.Subject, payload.Email, payload.Name ?? payload.Email);

        if (!ok)
        {
            return BadRequest(new { mensaje = $"No se pudo iniciar sesión con Google ({errorCodigo})." });
        }

        return Ok(new { token, correo = payload.Email, rol = "Cliente" });
    }

    private async Task<(bool Ok, string? Token, string? ErrorCodigo)> ProcesarUsuarioGoogleAsync(
        string sub, string email, string nombre)
    {
        // Buscamos primero por proveedor + identificador estable (sub), no solo por correo
        var usuario = await _userManager.FindByLoginAsync("Google", sub);

        if (usuario == null)
        {
            // Evitamos vincular silenciosamente una cuenta local preexistente
            var usuarioLocal = await _userManager.FindByEmailAsync(email);
            if (usuarioLocal != null)
            {
                return (false, null, "correo_local_existente");
            }

            usuario = new UsuarioApp
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                NombreCompleto = nombre,
                Activo = true,
                FechaRegistro = DateTime.UtcNow
            };

            var createResult = await _userManager.CreateAsync(usuario);
            if (!createResult.Succeeded)
            {
                return (false, null, "error_creacion_usuario");
            }

            await _userManager.AddToRoleAsync(usuario, "Cliente");
            await _userManager.AddLoginAsync(usuario, new UserLoginInfo("Google", sub, "Google"));

            var (perfilOk, _, _) = await CrearPerfilEnUsuariosApiAsync(
                usuario.Id, nombre, email, null, null, null, CancellationToken.None);

            if (!perfilOk)
            {
                await _userManager.DeleteAsync(usuario);
                return (false, null, "error_servicio_usuarios");
            }
        }

        if (!usuario.Activo)
        {
            return (false, null, "cuenta_deshabilitada");
        }

        var roles = await _userManager.GetRolesAsync(usuario);
        var jwt = _jwtService.GenerarToken(usuario, roles);
        return (true, jwt, null);
    }

    private async Task<(bool Ok, int StatusCode, string Mensaje)> CrearPerfilEnUsuariosApiAsync(
        string usuarioId, string nombreCompleto, string correo,
        string? telefono, string? ciudad, string? direccion, CancellationToken ct)
    {
        try
        {
            var client = _httpClientFactory.CreateClient("UsuariosApi");
            var payload = new
            {
                usuarioId,
                nombreCompleto,
                correo,
                telefono,
                ciudad,
                direccion
            };

            var respuesta = await client.PostAsJsonAsync("api/usuarios", payload, ct);
            if (!respuesta.IsSuccessStatusCode)
            {
                _logger.LogWarning("Usuarios.Api devolvió código {StatusCode} al crear perfil.", respuesta.StatusCode);
                return (false, StatusCodes.Status503ServiceUnavailable,
                    "No se pudo crear el perfil de usuario. El registro fue cancelado para mantener consistencia.");
            }

            return (true, StatusCodes.Status200OK, string.Empty);
        }
        catch (TaskCanceledException)
        {
            _logger.LogError("Timeout al comunicarse con Usuarios.Api durante el registro.");
            return (false, StatusCodes.Status408RequestTimeout,
                "El servicio de usuarios tardó demasiado en responder (timeout). El registro fue cancelado.");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError("No se pudo conectar con Usuarios.Api: {Mensaje}", ex.Message);
            return (false, StatusCodes.Status503ServiceUnavailable,
                "El servicio de usuarios no está disponible. El registro fue cancelado.");
        }
    }

    private async Task<bool> IntentarEnviarCorreoAsync(
        string usuarioId, string destinatario, string asunto, string cuerpoHtml, string tipo)
    {
        try
        {
            var client = _httpClientFactory.CreateClient("NotificacionesApi");
            var payload = new
            {
                usuarioId,
                destinatario,
                asunto,
                cuerpoHtml,
                tipo
            };

            var respuesta = await client.PostAsJsonAsync("api/notificaciones/enviar", payload);
            if (!respuesta.IsSuccessStatusCode)
            {
                _logger.LogWarning("Notificaciones.Api respondió {StatusCode} para envío {Tipo}.", respuesta.StatusCode, tipo);
                return false;
            }

            return true;
        }
        catch (TaskCanceledException)
        {
            _logger.LogError("Timeout al comunicarse con Notificaciones.Api para envío {Tipo}.", tipo);
            return false;
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError("Error de conexión con Notificaciones.Api para envío {Tipo}: {Mensaje}", tipo, ex.Message);
            return false;
        }
    }
}
