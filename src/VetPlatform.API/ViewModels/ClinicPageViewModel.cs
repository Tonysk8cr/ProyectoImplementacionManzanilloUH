using System.ComponentModel.DataAnnotations;
using VetPlatform.Application.Features.Organizations;
using VetPlatform.Application.Features.Scheduling;

namespace VetPlatform.API.ViewModels;

public class ClinicPageViewModel
{
    [Microsoft.AspNetCore.Mvc.ModelBinding.Validation.ValidateNever]
    public ClinicDirectoryDto Clinic { get; set; } = default!;
    [Microsoft.AspNetCore.Mvc.ModelBinding.Validation.ValidateNever]
    public ClinicProfileDto Profile { get; set; } = default!;
    public IReadOnlyList<ClinicVeterinarianDto> Veterinarians { get; set; } = Array.Empty<ClinicVeterinarianDto>();
    public IReadOnlyList<AvailabilitySlotDto> Slots { get; set; } = Array.Empty<AvailabilitySlotDto>();
    [Required(ErrorMessage = "Selecciona un veterinario de la clínica.")]
    public Guid? VetUserId { get; set; }
    [Required(ErrorMessage = "Indica el inicio del horario.")]
    public DateTime? StartTime { get; set; }
    [Required(ErrorMessage = "Indica el fin del horario.")]
    public DateTime? EndTime { get; set; }
}
