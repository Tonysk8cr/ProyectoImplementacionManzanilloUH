using VetPlatform.Application.Common;
namespace VetPlatform.Application.Features.Clinical;

public record RegisterVaccinationCommand(Guid PetId, string Vaccine, string? Batch, string? Dose, DateTimeOffset AppliedAt, DateTimeOffset? NextDoseAt, string? Notes);
public record VaccinationDto(Guid Id, Guid PetId, string Vaccine, string? Batch, string? Dose, DateTimeOffset AppliedAt, DateTimeOffset? NextDoseAt, string? Notes, string Veterinarian);
public interface IVaccinationService
{
    Task<Result<IReadOnlyList<VaccinationDto>>> GetByPetAsync(Guid petId, CancellationToken ct = default);
    Task<Result<VaccinationDto>> RegisterAsync(RegisterVaccinationCommand command, CancellationToken ct = default);
}
