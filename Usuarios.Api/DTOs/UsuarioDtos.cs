using System.ComponentModel.DataAnnotations;

namespace Usuarios.Api.DTOs;

public class CrearPerfilDto
{
    [Required]
    public string UsuarioId { get; set; } = string.Empty;

    [Required]
    [MaxLength(120)]
    public string NombreCompleto { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    public string Correo { get; set; } = string.Empty;

    [MaxLength(20)]
    public string? Telefono { get; set; }

    [MaxLength(80)]
    public string? Ciudad { get; set; }

    [MaxLength(200)]
    public string? Direccion { get; set; }
}

public class ActualizarPerfilDto
{
    [Required(ErrorMessage = "El nombre completo es obligatorio.")]
    [MaxLength(120)]
    public string NombreCompleto { get; set; } = string.Empty;

    [MaxLength(20)]
    public string? Telefono { get; set; }

    [MaxLength(80)]
    public string? Ciudad { get; set; }

    [MaxLength(200)]
    public string? Direccion { get; set; }
}
