using VetPlatform.Application.Common;
using VetPlatform.Domain.Enums;

namespace VetPlatform.Application.Features.Organizations;

public record ClinicDirectoryDto(Guid Id, string Name, string Address, string Phone, string Status, bool CanManageAppointments, bool CanPublishSlots);
public record ClinicVeterinarianDto(Guid Id, string Name);

/// <summary>F106 / PBI #21: filtros aprobados (texto en nombre o ubicación, servicio, con horarios disponibles).</summary>
public record ClinicSearchQuery(string? Text, VetServiceType? Service, bool WithAvailability, int Page = 1)
{
    public const int PageSize = 12;
    public const int MaxTextLength = 100;
}

public record ClinicSearchItemDto(Guid Id, string Name, string Address, string Phone, IReadOnlyList<VetServiceType> Services, bool HasAvailability, bool CanManageAppointments);
public record OpeningHoursDto(DayOfWeek Day, TimeOnly Opens, TimeOnly Closes);

/// <summary>F106 / PBI #25: perfil con contacto, horario, servicios y profesionales.</summary>
public record ClinicProfileDto(ClinicDirectoryDto Clinic, string? Email, IReadOnlyList<OpeningHoursDto> Hours, IReadOnlyList<VetServiceType> Services,
    IReadOnlyList<ClinicVeterinarianDto> Professionals, bool CanBook, bool CanEditProfile);

public record UpdateClinicProfileCommand(Guid ClinicId, string? Email, string Phone, string Address, IReadOnlyList<OpeningHoursDto> Hours, IReadOnlyList<VetServiceType> Services);

public interface IClinicDirectoryService
{
    Task<Result<IReadOnlyList<ClinicDirectoryDto>>> GetClinicsAsync(CancellationToken ct = default);
    Task<Result<ClinicDirectoryDto>> GetClinicAsync(Guid id, CancellationToken ct = default);
    Task<Result<IReadOnlyList<ClinicVeterinarianDto>>> GetVeterinariansAsync(Guid clinicId, CancellationToken ct = default);
    Task<Result<PagedResult<ClinicSearchItemDto>>> SearchAsync(ClinicSearchQuery query, CancellationToken ct = default);
    Task<Result<ClinicProfileDto>> GetProfileAsync(Guid id, CancellationToken ct = default);
    Task<Result<bool>> UpdateProfileAsync(UpdateClinicProfileCommand cmd, CancellationToken ct = default);
}
