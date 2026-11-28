using System.ComponentModel.DataAnnotations;

namespace Usuarios.Api.Models;

// Perfil de usuario almacenado en UsuariosDB (vinculado por UsuarioId sin FK entre BDs)
public class PerfilUsuario
{
    public int Id { get; set; }

    [Required]
    [MaxLength(100)]
    public string UsuarioId { get; set; } = string.Empty;

    [Required]
    [MaxLength(120)]
    public string NombreCompleto { get; set; } = string.Empty;

    [Required]
    [MaxLength(150)]
    public string Correo { get; set; } = string.Empty;

    [MaxLength(20)]
    public string? Telefono { get; set; }

    [MaxLength(80)]
    public string? Ciudad { get; set; }

    [MaxLength(200)]
    public string? Direccion { get; set; }

    public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;
    public DateTime? FechaActualizacion { get; set; }
}
