using System.ComponentModel.DataAnnotations;

namespace Notificaciones.Api.Models;

// Registro de estado de cada correo enviado (sin guardar tokens ni contraseñas)
public class EnvioCorreo
{
    public int Id { get; set; }

    [MaxLength(100)]
    public string? UsuarioId { get; set; }

    [Required]
    [MaxLength(150)]
    public string Destinatario { get; set; } = string.Empty;

    [Required]
    [MaxLength(200)]
    public string Asunto { get; set; } = string.Empty;

    [Required]
    [MaxLength(50)]
    public string Tipo { get; set; } = "General";

    [Required]
    [MaxLength(30)]
    public string Estado { get; set; } = "Enviado";

    [MaxLength(300)]
    public string? DetalleError { get; set; }

    public DateTime FechaEnvio { get; set; } = DateTime.UtcNow;
}
