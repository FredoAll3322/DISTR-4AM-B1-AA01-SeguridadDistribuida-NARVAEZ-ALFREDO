using Microsoft.AspNetCore.Identity;

namespace Auth.Api.Models;

public class UsuarioApp : IdentityUser
{
    public string NombreCompleto { get; set; } = string.Empty;
    public bool Activo { get; set; } = true;
    public DateTime FechaRegistro { get; set; } = DateTime.UtcNow;
}
