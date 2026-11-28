using System.ComponentModel.DataAnnotations;

namespace Auth.Api.DTOs;

public class RegistroDto
{
    [Required(ErrorMessage = "El nombre completo es obligatorio.")]
    [MaxLength(120)]
    public string NombreCompleto { get; set; } = string.Empty;

    [Required(ErrorMessage = "El correo es obligatorio.")]
    [EmailAddress(ErrorMessage = "El correo no tiene un formato válido.")]
    public string Correo { get; set; } = string.Empty;

    [Required(ErrorMessage = "La contraseña es obligatoria.")]
    [MinLength(8, ErrorMessage = "La contraseña debe tener al menos 8 caracteres.")]
    public string Contrasena { get; set; } = string.Empty;

    [Required(ErrorMessage = "La confirmación de contraseña es obligatoria.")]
    [Compare(nameof(Contrasena), ErrorMessage = "Las contraseñas no coinciden.")]
    public string ConfirmarContrasena { get; set; } = string.Empty;

    [MaxLength(20)]
    public string? Telefono { get; set; }

    [MaxLength(80)]
    public string? Ciudad { get; set; }

    [MaxLength(200)]
    public string? Direccion { get; set; }
}

public class LoginDto
{
    [Required(ErrorMessage = "El correo es obligatorio.")]
    [EmailAddress]
    public string Correo { get; set; } = string.Empty;

    [Required(ErrorMessage = "La contraseña es obligatoria.")]
    public string Contrasena { get; set; } = string.Empty;
}

public class OlvideContrasenaDto
{
    [Required(ErrorMessage = "El correo es obligatorio.")]
    [EmailAddress]
    public string Correo { get; set; } = string.Empty;
}

public class RestablecerContrasenaDto
{
    [Required]
    [EmailAddress]
    public string Correo { get; set; } = string.Empty;

    [Required]
    public string Token { get; set; } = string.Empty;

    [Required]
    [MinLength(8, ErrorMessage = "La nueva contraseña debe tener al menos 8 caracteres.")]
    public string NuevaContrasena { get; set; } = string.Empty;

    [Required]
    [Compare(nameof(NuevaContrasena), ErrorMessage = "Las contraseñas no coinciden.")]
    public string ConfirmarContrasena { get; set; } = string.Empty;
}

public class CambiarContrasenaDto
{
    [Required]
    public string ContrasenaActual { get; set; } = string.Empty;

    [Required]
    [MinLength(8, ErrorMessage = "La nueva contraseña debe tener al menos 8 caracteres.")]
    public string NuevaContrasena { get; set; } = string.Empty;

    [Required]
    [Compare(nameof(NuevaContrasena), ErrorMessage = "Las contraseñas no coinciden.")]
    public string ConfirmarContrasena { get; set; } = string.Empty;
}

public class GoogleTokenDto
{
    [Required(ErrorMessage = "El ID token de Google es obligatorio.")]
    public string IdToken { get; set; } = string.Empty;
}

public class CambiarRolDto
{
    [Required]
    public string Rol { get; set; } = string.Empty;
}

public class CambiarEstadoDto
{
    [Required]
    public bool Activo { get; set; }
}
