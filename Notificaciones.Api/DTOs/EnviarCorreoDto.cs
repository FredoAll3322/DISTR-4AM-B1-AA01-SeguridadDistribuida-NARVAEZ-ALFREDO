using System.ComponentModel.DataAnnotations;

namespace Notificaciones.Api.DTOs;

public class EnviarCorreoDto
{
    public string? UsuarioId { get; set; }

    [Required(ErrorMessage = "El destinatario es obligatorio.")]
    [EmailAddress(ErrorMessage = "El correo destinatario no es válido.")]
    public string Destinatario { get; set; } = string.Empty;

    [Required(ErrorMessage = "El asunto es obligatorio.")]
    public string Asunto { get; set; } = string.Empty;

    [Required(ErrorMessage = "El cuerpo del mensaje es obligatorio.")]
    public string CuerpoHtml { get; set; } = string.Empty;

    public string Tipo { get; set; } = "General";
}
