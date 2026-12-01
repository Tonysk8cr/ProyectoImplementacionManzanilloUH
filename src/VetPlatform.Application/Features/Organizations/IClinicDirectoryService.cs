using VetPlatform.Application.Common;

namespace VetPlatform.Application.Features.Organizations;

public record ClinicDirectoryDto(Guid Id, string Name, string Address, string Phone, string Status, bool CanManageAppointments, bool CanPublishSlots);
public record ClinicVeterinarianDto(Guid Id, string Name);

public interface IClinicDirectoryService
{
    Task<Result<IReadOnlyList<ClinicDirectoryDto>>> GetClinicsAsync(CancellationToken ct = default);
    Task<Result<ClinicDirectoryDto>> GetClinicAsync(Guid id, CancellationToken ct = default);
    Task<Result<IReadOnlyList<ClinicVeterinarianDto>>> GetVeterinariansAsync(Guid clinicId, CancellationToken ct = default);
}
