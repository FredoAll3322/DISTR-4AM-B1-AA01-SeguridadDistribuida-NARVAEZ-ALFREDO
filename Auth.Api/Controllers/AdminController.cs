using Auth.Api.DTOs;
using Auth.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Auth.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Administrador")]
public class AdminController : ControllerBase
{
    private readonly UserManager<UsuarioApp> _userManager;

    public AdminController(UserManager<UsuarioApp> userManager)
    {
        _userManager = userManager;
    }

    [HttpGet("usuarios")]
    public async Task<IActionResult> ListarUsuarios()
    {
        var usuarios = await _userManager.Users
            .OrderByDescending(u => u.FechaRegistro)
            .ToListAsync();

        var resultado = new List<object>();
        foreach (var u in usuarios)
        {
            var roles = await _userManager.GetRolesAsync(u);
            resultado.Add(new
            {
                u.Id,
                u.NombreCompleto,
                u.Email,
                u.Activo,
                u.FechaRegistro,
                Roles = roles
            });
        }

        return Ok(resultado);
    }

    [HttpPut("usuarios/{id}/rol")]
    public async Task<IActionResult> CambiarRol(string id, [FromBody] CambiarRolDto dto)
    {
        if (dto.Rol != "Cliente" && dto.Rol != "Administrador")
        {
            return BadRequest(new { mensaje = "Rol inválido. Solo se permite 'Cliente' o 'Administrador'." });
        }

        var usuario = await _userManager.FindByIdAsync(id);
        if (usuario == null)
        {
            return NotFound(new { mensaje = "Usuario no encontrado." });
        }

        var rolesActuales = await _userManager.GetRolesAsync(usuario);
        var esAdminActual = rolesActuales.Contains("Administrador");

        // Protección del último administrador activo
        if (esAdminActual && dto.Rol == "Cliente" && usuario.Activo)
        {
            var adminsActivos = await ContarAdminsActivosAsync();
            if (adminsActivos <= 1)
            {
                return BadRequest(new { mensaje = "No se puede quitar el rol al último administrador activo." });
            }
        }

        await _userManager.RemoveFromRolesAsync(usuario, rolesActuales);
        await _userManager.AddToRoleAsync(usuario, dto.Rol);

        return Ok(new { mensaje = $"Rol actualizado a {dto.Rol}.", usuarioId = usuario.Id, rol = dto.Rol });
    }

    [HttpPut("usuarios/{id}/estado")]
    public async Task<IActionResult> CambiarEstado(string id, [FromBody] CambiarEstadoDto dto)
    {
        var usuario = await _userManager.FindByIdAsync(id);
        if (usuario == null)
        {
            return NotFound(new { mensaje = "Usuario no encontrado." });
        }

        // Protección del último administrador activo
        if (!dto.Activo && usuario.Activo && await _userManager.IsInRoleAsync(usuario, "Administrador"))
        {
            var adminsActivos = await ContarAdminsActivosAsync();
            if (adminsActivos <= 1)
            {
                return BadRequest(new { mensaje = "No se puede deshabilitar al último administrador activo." });
            }
        }

        usuario.Activo = dto.Activo;
        await _userManager.UpdateAsync(usuario);

        return Ok(new
        {
            mensaje = dto.Activo ? "Cuenta habilitada." : "Cuenta deshabilitada.",
            usuarioId = usuario.Id,
            activo = usuario.Activo
        });
    }

    private async Task<int> ContarAdminsActivosAsync()
    {
        var admins = await _userManager.GetUsersInRoleAsync("Administrador");
        return admins.Count(a => a.Activo);
    }
}
