using Microsoft.EntityFrameworkCore;
using VetPlatform.Application.Common;
using VetPlatform.Application.Features.Organizations;
using VetPlatform.Application.Features.Scheduling;
using VetPlatform.Domain.Entities.Organizations;
using VetPlatform.Domain.Enums;
using VetPlatform.Infrastructure.Data;

namespace VetPlatform.Infrastructure.Services;

public class ClinicDirectoryService(AppDbContext db, ICurrentUserService user, IClinicAppointmentService appointments) : IClinicDirectoryService
{
    private bool IsStaff => user.IsInRole(UserRole.PlatformAdmin) || user.IsInRole(UserRole.ClinicAdmin) ||
        user.IsInRole(UserRole.AttendingVet) || user.IsInRole(UserRole.EmergencyVet) || user.IsInRole(UserRole.ExternalVet);

    private async Task<IQueryable<Clinic>> VisibleAsync(CancellationToken ct)
    {
        var query = db.Clinics.AsNoTracking();
        if (IsStaff)
        {
            var allowed = await appointments.GetClinicsAsync(ct);
            var ids = allowed.Value?.Select(c => c.Id).ToArray() ?? Array.Empty<Guid>();
            return query.Where(c => ids.Contains(c.Id));
        }
        return query.Where(c => c.Status == ClinicStatus.Active);
    }

    private async Task<IReadOnlyList<ClinicDirectoryDto>> MapAsync(IQueryable<Clinic> query, CancellationToken ct)
    {
        var list = await query.OrderBy(c => c.Name).ToListAsync(ct);
        var adminIds = await db.UserRoleAssignments.Where(r => r.UserId == user.UserId && r.Role == UserRole.ClinicAdmin && r.RevokedAt == null && r.OrganizationId != null)
            .Select(r => r.OrganizationId!.Value).ToListAsync(ct);
        return list.Select(c => new ClinicDirectoryDto(c.Id, c.Name, c.Address, c.Phone, c.Status.ToString(), IsStaff,
            IsStaff && c.Status == ClinicStatus.Active && (user.IsInRole(UserRole.PlatformAdmin) || c.RepresentativeUserId == user.UserId || (user.IsInRole(UserRole.ClinicAdmin) && adminIds.Contains(c.Id))))).ToList();
    }

    public async Task<Result<IReadOnlyList<ClinicDirectoryDto>>> GetClinicsAsync(CancellationToken ct = default)
    {
        if (user.UserId == null) return Result<IReadOnlyList<ClinicDirectoryDto>>.Forbidden();
        return Result<IReadOnlyList<ClinicDirectoryDto>>.Ok(await MapAsync(await VisibleAsync(ct), ct));
    }

    public async Task<Result<ClinicDirectoryDto>> GetClinicAsync(Guid id, CancellationToken ct = default)
    {
        if (user.UserId == null) return Result<ClinicDirectoryDto>.Forbidden();
        var list = await MapAsync((await VisibleAsync(ct)).Where(c => c.Id == id), ct);
        return list.Count == 0 ? Result<ClinicDirectoryDto>.NotFound("Clínica no encontrada o sin acceso.") : Result<ClinicDirectoryDto>.Ok(list[0]);
    }

    public async Task<Result<IReadOnlyList<ClinicVeterinarianDto>>> GetVeterinariansAsync(Guid clinicId, CancellationToken ct = default)
    {
        var clinic = await GetClinicAsync(clinicId, ct);
        if (!clinic.Success || !clinic.Value!.CanPublishSlots) return Result<IReadOnlyList<ClinicVeterinarianDto>>.Forbidden();
        var vets = await db.Users.Where(u => !u.IsSuspended && u.IsVerified && db.UserRoleAssignments.Any(r => r.UserId == u.Id && r.RevokedAt == null && (r.Role == UserRole.AttendingVet || r.Role == UserRole.EmergencyVet || r.Role == UserRole.ExternalVet)) && db.ClinicMembers.Any(m => m.ClinicId == clinicId && m.UserId == u.Id && m.LeftAt == null))
            .OrderBy(u => u.FullName).Select(u => new ClinicVeterinarianDto(u.Id, u.FullName)).ToListAsync(ct);
        return Result<IReadOnlyList<ClinicVeterinarianDto>>.Ok(vets);
    }
}
