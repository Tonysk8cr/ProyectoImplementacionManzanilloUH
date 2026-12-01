using Microsoft.EntityFrameworkCore;
using VetPlatform.Application.Common;
using VetPlatform.Application.Features.Audit;
using VetPlatform.Application.Features.Clinical;
using VetPlatform.Domain.Entities.Audit;
using VetPlatform.Domain.Entities.Clinical;
using VetPlatform.Domain.Enums;
using VetPlatform.Infrastructure.Data;
namespace VetPlatform.Infrastructure.Services;

public class VaccinationService(AppDbContext db, ClinicalAccessGuard guard, ICurrentUserService user, TimeProvider time, IUnitOfWork uow, IAuditService audit) : IVaccinationService
{
    public async Task<Result<IReadOnlyList<VaccinationDto>>> GetByPetAsync(Guid petId, CancellationToken ct = default)
    {
        if (user.UserId == null) return Result<IReadOnlyList<VaccinationDto>>.Forbidden();
        var pet = await db.Pets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == petId, ct);
        if (pet == null) return Result<IReadOnlyList<VaccinationDto>>.NotFound("Mascota no encontrada.");
        if (await guard.GetReadAccessAsync(pet, user.UserId.Value, user.Roles, ct) == ClinicalAccessLevel.None) return Result<IReadOnlyList<VaccinationDto>>.Forbidden();
        var list = await (from v in db.Vaccinations.AsNoTracking()
                          join vet in db.Users on v.VetUserId equals vet.Id
                          where v.PetId == petId
                          select new VaccinationDto(v.Id, v.PetId, v.Vaccine, v.Batch, v.Dose, v.AppliedAt, v.NextDoseAt, v.Notes, vet.FullName)).ToListAsync(ct);
        await audit.LogAsync(user.UserId.Value, AuditAction.Read, "Vaccination", petId.ToString(), user.OrganizationId, AuditLog.Results.Allowed, null, ct);
        return Result<IReadOnlyList<VaccinationDto>>.Ok(list.OrderByDescending(v => v.AppliedAt).ThenBy(v => v.Id).ToList());
    }
    public async Task<Result<VaccinationDto>> RegisterAsync(RegisterVaccinationCommand cmd, CancellationToken ct = default)
    {
        if (user.UserId == null || !await guard.CanWriteAsAttendingVetAsync(cmd.PetId, user.UserId.Value, user.Roles, ct)) return Result<VaccinationDto>.Forbidden();
        var pet = await db.Pets.FirstOrDefaultAsync(p => p.Id == cmd.PetId, ct); if (pet == null) return Result<VaccinationDto>.NotFound("Mascota no encontrada.");
        if (string.IsNullOrWhiteSpace(cmd.Vaccine) || cmd.Vaccine.Trim().Length > 200 || cmd.Batch?.Length > 100 || cmd.Dose?.Length > 100 || cmd.Notes?.Length > 2000)
            return Result<VaccinationDto>.Invalid("Indica la vacuna y respeta la longitud máxima de los campos.");
        if (cmd.AppliedAt > time.GetUtcNow().AddMinutes(5) || cmd.NextDoseAt <= cmd.AppliedAt) return Result<VaccinationDto>.Invalid("La aplicación no puede ser futura y la próxima dosis debe ser posterior.");
        return await uow.ExecuteInTransactionAsync(async () =>
        {
            var entity = new Vaccination { PetId = pet.Id, VetUserId = user.UserId.Value, Vaccine = cmd.Vaccine.Trim(), Batch = cmd.Batch?.Trim(), Dose = cmd.Dose?.Trim(), AppliedAt = cmd.AppliedAt.ToUniversalTime(), NextDoseAt = cmd.NextDoseAt?.ToUniversalTime(), Notes = cmd.Notes?.Trim(), CreatedAt = time.GetUtcNow() };
            db.Vaccinations.Add(entity);
            if (entity.NextDoseAt > time.GetUtcNow()) db.Notifications.Add(ReminderService.Create(pet.OwnerId, entity.Id, ReminderService.VaccinationReminder, pet.Name, $"Próxima dosis: {entity.Vaccine}", entity.NextDoseAt.Value, time.GetUtcNow()));
            await uow.SaveChangesAsync(ct);
            await audit.LogAsync(user.UserId.Value, AuditAction.Create, "Vaccination", entity.Id.ToString(), user.OrganizationId, AuditLog.Results.Allowed, null, ct);
            var name = await db.Users.Where(u => u.Id == user.UserId).Select(u => u.FullName).FirstAsync(ct);
            return Result<VaccinationDto>.Ok(new(entity.Id, pet.Id, entity.Vaccine, entity.Batch, entity.Dose, entity.AppliedAt, entity.NextDoseAt, entity.Notes, name));
        }, ct);
    }
}
