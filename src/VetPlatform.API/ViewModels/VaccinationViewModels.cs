using System.ComponentModel.DataAnnotations;
using VetPlatform.Application.Features.Clinical;
namespace VetPlatform.API.ViewModels;

public class VaccinationFormViewModel
{
    public Guid PetId { get; set; }
    public string PetName { get; set; } = "";
    [Required, StringLength(200)] public string Vaccine { get; set; } = "";
    [StringLength(100)] public string? Batch { get; set; }
    [StringLength(100)] public string? Dose { get; set; }
    [Required] public DateTime? AppliedAt { get; set; }
    public DateTime? NextDoseAt { get; set; }
    [StringLength(2000)] public string? Notes { get; set; }
}
public record VaccinationListViewModel(PetDto Pet, IReadOnlyList<VaccinationDto> Vaccinations, bool CanWrite);
