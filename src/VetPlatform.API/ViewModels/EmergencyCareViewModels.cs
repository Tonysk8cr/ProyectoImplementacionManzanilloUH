using System.ComponentModel.DataAnnotations;
using VetPlatform.Application.Features.Emergency;

namespace VetPlatform.API.ViewModels;

public class EmergencyLookupViewModel
{
    public string? Code { get; set; }
    public PetSummaryForEmergencyDto? Pet { get; set; }

    [Required(ErrorMessage = "Indica el motivo del acceso urgente.")]
    [StringLength(500, MinimumLength = 10, ErrorMessage = "El motivo debe tener entre 10 y 500 caracteres.")]
    public string? Reason { get; set; }
}

public class EmergencyAttendanceViewModel
{
    public EmergencyAccessDto? Access { get; set; }
    public PetSummaryForEmergencyDto? Pet { get; set; }

    [Required(ErrorMessage = "Indica la fecha y hora de la atención.")]
    public DateTime? AttendanceDate { get; set; }

    [Required(ErrorMessage = "Los hallazgos son obligatorios."), StringLength(4000)]
    public string? Findings { get; set; }

    [Required(ErrorMessage = "Las acciones realizadas son obligatorias."), StringLength(4000)]
    public string? Actions { get; set; }

    [StringLength(4000)]
    public string? Instructions { get; set; }
}
