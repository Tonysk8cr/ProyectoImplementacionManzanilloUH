using Microsoft.EntityFrameworkCore;
using VetPlatform.Application.Common;
using VetPlatform.Application.Features.Audit;
using VetPlatform.Application.Features.Scheduling;
using VetPlatform.Domain.Entities.Audit;
using VetPlatform.Domain.Entities.Scheduling;
using VetPlatform.Domain.Enums;
using VetPlatform.Infrastructure.Data;

namespace VetPlatform.Infrastructure.Services;

public class AppointmentOperationsService(AppDbContext db, ICurrentUserService user, IUnitOfWork uow, TimeProvider time,
    INotificationService notifications, IReminderService reminders, IAuditService audit) : IAppointmentOperationsService
{
    private bool IsOwner => user.UserId.HasValue && user.IsInRole(UserRole.PetOwner);
    public async Task<Result<IReadOnlyList<OwnerAppointmentDto>>> GetMineAsync(CancellationToken ct = default)
    {
        if (!IsOwner) return Result<IReadOnlyList<OwnerAppointmentDto>>.Forbidden();
        var rows = await (from a in db.Appointments.AsNoTracking()
                          join p in db.Pets on a.PetId equals p.Id
                          join c in db.Clinics on a.ClinicId equals c.Id
                          join v in db.Users on a.VetUserId equals v.Id
                          join s in db.AvailabilitySlots on a.SlotId equals s.Id
                          where a.OwnerId == user.UserId
                          select new OwnerAppointmentDto { Id = a.Id, PetId = p.Id, ClinicId = c.Id, Pet = p.Name, Clinic = c.Name, Vet = v.FullName, Reason = a.Reason, Status = a.Status, StartTime = s.StartTime }).ToListAsync(ct);
        return Result<IReadOnlyList<OwnerAppointmentDto>>.Ok(rows.OrderByDescending(a => a.StartTime).ToList());
    }

    public async Task<Result<bool>> CancelAsync(Guid id, CancellationToken ct = default)
    {
        if (!IsOwner) return Result<bool>.Forbidden();
        if (!await db.Appointments.AnyAsync(a => a.Id == id && a.OwnerId == user.UserId, ct)) return Result<bool>.NotFound("Cita no encontrada.");
        try
        {
            return await uow.ExecuteInTransactionAsync(async () =>
            {
                var appointment = await db.Appointments.AsNoTracking().FirstAsync(a => a.Id == id, ct);
                if (appointment.Status == Appointment.Statuses.Cancelled) return Result<bool>.Ok(true);
                var result = await reminders.CancelAppointmentAsync(id, ct);
                if (result.Success) await audit.LogAsync(user.UserId!.Value, AuditAction.Update, "Appointment", id.ToString(), null, AuditLog.Results.Allowed, "owner-cancellation", ct);
                return result;
            }, ct);
        }
        catch (DbUpdateConcurrencyException) { uow.DiscardUnsavedChanges(); return Result<bool>.Conflict("La cita cambió. Actualiza la página."); }
    }

    public async Task<Result<bool>> RescheduleAsync(Guid id, Guid slotId, CancellationToken ct = default)
    {
        if (!IsOwner) return Result<bool>.Forbidden();
        try
        {
            return await uow.ExecuteInTransactionAsync(async () =>
            {
                var appt = await db.Appointments.FirstOrDefaultAsync(a => a.Id == id && a.OwnerId == user.UserId, ct);
                if (appt == null) return Result<bool>.NotFound("Cita no encontrada.");
                if (appt.Status != Appointment.Statuses.Booked) return Result<bool>.Conflict("Solo se pueden reprogramar citas reservadas.");
                var previous = await db.AvailabilitySlots.FirstOrDefaultAsync(s => s.Id == appt.SlotId, ct);
                if (previous == null || previous.StartTime <= time.GetUtcNow()) return Result<bool>.Conflict("La cita ya comenzó y no se puede reprogramar.");
                if (slotId == previous.Id) return Result<bool>.Ok(true);
                var next = await db.AvailabilitySlots.FirstOrDefaultAsync(s => s.Id == slotId, ct);
                if (next == null || next.ClinicId != appt.ClinicId) return Result<bool>.Invalid("Selecciona un horario de la misma clínica.");
                if (next.IsBooked || next.StartTime <= time.GetUtcNow() || await db.Appointments.AnyAsync(a => a.SlotId == next.Id && a.Status == Appointment.Statuses.Booked, ct))
                    return Result<bool>.Conflict("El nuevo horario ya no está disponible.");
                if (!await db.Clinics.AnyAsync(c => c.Id == next.ClinicId && c.Status == ClinicStatus.Active, ct) ||
                    !await db.Users.AnyAsync(u => u.Id == next.VetUserId && u.IsVerified && !u.IsSuspended, ct) ||
                    !await db.UserRoleAssignments.AnyAsync(r => r.UserId == next.VetUserId && r.RevokedAt == null && (r.Role == UserRole.AttendingVet || r.Role == UserRole.EmergencyVet || r.Role == UserRole.ExternalVet), ct) ||
                    !await db.ClinicMembers.AnyAsync(m => m.ClinicId == next.ClinicId && m.UserId == next.VetUserId && m.LeftAt == null, ct))
                    return Result<bool>.Conflict("La clínica o el veterinario ya no están disponibles.");
                var pet = await db.Pets.FirstOrDefaultAsync(p => p.Id == appt.PetId, ct);
                if (pet == null) return Result<bool>.NotFound("Mascota no encontrada.");
                previous.IsBooked = false; previous.Version++;
                next.IsBooked = true; next.Version++;
                appt.SlotId = next.Id; appt.VetUserId = next.VetUserId;
                var oldMessages = await db.Notifications.Where(n => n.RelatedEntityId == id &&
                    (n.RelatedEntityType == ReminderService.AppointmentReminder || n.RelatedEntityType == "Appointment") &&
                    (n.Status == NotificationStatus.Pending || n.Status == NotificationStatus.Failed)).ToListAsync(ct);
                foreach (var message in oldMessages) message.Status = NotificationStatus.Cancelled;
                await notifications.EnqueueAppointmentReminderAsync(appt.OwnerId, id, pet.Name, appt.Reason, next.StartTime, ct);
                await notifications.EnqueueAsync(appt.OwnerId, "Cita reprogramada", $"Cita para {pet.Name}: {next.StartTime.ToOffset(TimeSpan.FromHours(-6)):dd/MM/yyyy HH:mm} (Costa Rica).", id, "Appointment", ct);
                await notifications.EnqueueAsync(next.VetUserId, "Cita reprogramada", $"Cita para {pet.Name}: {next.StartTime:u}.", id, "Appointment", ct);
                await uow.SaveChangesAsync(ct);
                await audit.LogAsync(user.UserId!.Value, AuditAction.Update, "Appointment", id.ToString(), appt.ClinicId, AuditLog.Results.Allowed, "rescheduled", ct);
                return Result<bool>.Ok(true);
            }, ct);
        }
        catch (DbUpdateException) { uow.DiscardUnsavedChanges(); return Result<bool>.Conflict("El horario cambió durante la reserva. Actualiza e inténtalo otra vez."); }
    }
}
