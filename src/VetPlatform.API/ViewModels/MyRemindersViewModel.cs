using System.ComponentModel.DataAnnotations;
using VetPlatform.Application.Features.Clinical;
using VetPlatform.Application.Features.Scheduling;

namespace VetPlatform.API.ViewModels;

public class MyRemindersViewModel
{
    [Required(ErrorMessage = "Selecciona tu mascota.")]
    public Guid? PetId { get; set; }
    [Required(ErrorMessage = "Indica el cuidado que necesita tu mascota.")]
    [StringLength(500)]
    public string Reason { get; set; } = string.Empty;
    [Required(ErrorMessage = "Selecciona la fecha y hora del cuidado.")]
    public DateTime? CareAt { get; set; }
    public IReadOnlyList<PetDto> Pets { get; set; } = Array.Empty<PetDto>();
    public IReadOnlyList<ReminderDto> Reminders { get; set; } = Array.Empty<ReminderDto>();
    public static string StatusLabel(string value) => value switch
    {
        "Sent" => "Disponible", "Pending" => "Programado", "Failed" => "En reintento", "Cancelled" => "Cancelado", _ => value
    };
}
