using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using VetPlatform.Application.Common;
using VetPlatform.Application.Features.Clinical;
using VetPlatform.Application.Features.Organizations;
using VetPlatform.Application.Features.Scheduling;
using VetPlatform.Domain.Entities.Scheduling;
using VetPlatform.Domain.Enums;
using VetPlatform.Infrastructure;
using VetPlatform.Infrastructure.Data;
using VetPlatform.Infrastructure.Services;
using Xunit;
namespace VetPlatform.Application.Tests;

public class BacklogCompletionTests : IDisposable
{
    private readonly TestFixture _f = new();
    public void Dispose() => _f.Dispose();
    private async Task<(ClinicalScenario Scenario, Guid Appointment, Guid Old, Guid Next)> Book()
    {
        var s = await ClinicalScenario.CreateAsync(_f);
        _f.CurrentUser.As(s.AdminId, UserRole.PlatformAdmin);
        using var scope = _f.NewScope(); var schedule = _f.Get<ISchedulingService>(scope);
        var old = await schedule.CreateSlotAsync(new(s.ClinicId, s.VetId, _f.Clock.Now.AddDays(2), _f.Clock.Now.AddDays(2).AddMinutes(30)));
        var next = await schedule.CreateSlotAsync(new(s.ClinicId, s.VetId, _f.Clock.Now.AddDays(3), _f.Clock.Now.AddDays(3).AddMinutes(30)));
        _f.CurrentUser.As(s.OwnerId, UserRole.PetOwner);
        var booked = await schedule.BookAppointmentAsync(new(s.PetId, old.Value!.Id, "Consulta"));
        Assert.True(booked.Success); return (s, booked.Value!.Id, old.Value.Id, next.Value!.Id);
    }
    [Fact]
    public async Task Reschedule_is_atomic_updates_reminders_and_rejects_other_owners()
    {
        var (s, id, old, next) = await Book(); using (var scope = _f.NewScope()) Assert.True((await _f.Get<IAppointmentOperationsService>(scope).RescheduleAsync(id, next)).Success);
        using var check = _f.NewScope(); var db = _f.Get<AppDbContext>(check);
        Assert.False((await db.AvailabilitySlots.SingleAsync(x => x.Id == old)).IsBooked);
        Assert.True((await db.AvailabilitySlots.SingleAsync(x => x.Id == next)).IsBooked);
        Assert.Equal(next, (await db.Appointments.SingleAsync(x => x.Id == id)).SlotId);
        Assert.Equal(1, await db.Notifications.CountAsync(n => n.RelatedEntityId == id && n.RelatedEntityType == ReminderService.AppointmentReminder && n.Status == NotificationStatus.Pending));
        Assert.Equal(1, await db.Notifications.CountAsync(n => n.RelatedEntityId == id && n.RelatedEntityType == ReminderService.AppointmentReminder && n.Status == NotificationStatus.Cancelled));
        var stranger = await _f.SeedUserAsync(UserRole.PetOwner); _f.CurrentUser.As(stranger, UserRole.PetOwner);
        using var outsider = _f.NewScope(); var operations = _f.Get<IAppointmentOperationsService>(outsider);
        Assert.Empty((await operations.GetMineAsync()).Value!);
        Assert.Equal(ErrorType.NotFound, (await operations.RescheduleAsync(id, old)).ErrorType);
        Assert.Equal(ErrorType.NotFound, (await operations.CancelAsync(id)).ErrorType);
    }
    [Fact]
    public async Task T16_CA05_Repeated_cancellation_preserves_slot_notifications_and_single_audit()
    {
        var (_, id, old, _) = await Book();
        for (var request = 0; request < 2; request++)
        {
            using var scope = _f.NewScope();
            Assert.True((await _f.Get<IAppointmentOperationsService>(scope).CancelAsync(id)).Success);
        }
        using var check = _f.NewScope();
        var db = _f.Get<AppDbContext>(check);
        Assert.Equal(Appointment.Statuses.Cancelled, (await db.Appointments.SingleAsync(a => a.Id == id)).Status);
        Assert.False((await db.AvailabilitySlots.SingleAsync(s => s.Id == old)).IsBooked);
        Assert.False(await db.Notifications.AnyAsync(n => n.RelatedEntityId == id && n.RelatedEntityType == ReminderService.AppointmentReminder && n.Status == NotificationStatus.Pending));
        Assert.Equal(1, await db.AuditLogs.CountAsync(a => a.ResourceId == id.ToString() && a.Context == "owner-cancellation"));
    }

    [Fact]
    public async Task Occupied_reschedule_target_does_not_release_the_existing_reservation()
    {
        var (_, id, old, next) = await Book(); using (var scope = _f.NewScope())
        {
            var db = _f.Get<AppDbContext>(scope); (await db.AvailabilitySlots.SingleAsync(x => x.Id == next)).IsBooked = true; await db.SaveChangesAsync();
            Assert.Equal(ErrorType.Conflict, (await _f.Get<IAppointmentOperationsService>(scope).RescheduleAsync(id, next)).ErrorType);
        }
        using var check = _f.NewScope(); var verify = _f.Get<AppDbContext>(check);
        Assert.True((await verify.AvailabilitySlots.SingleAsync(x => x.Id == old)).IsBooked);
        Assert.Equal(old, (await verify.Appointments.SingleAsync(x => x.Id == id)).SlotId);
    }
    [Fact]
    public async Task Clinic_admin_can_publish_without_cookie_organization_claims()
    {
        var s = await ClinicalScenario.CreateAsync(_f); var admin = await _f.SeedUserAsync(UserRole.ClinicAdmin, orgId: s.ClinicId);
        _f.CurrentUser.As(admin, UserRole.ClinicAdmin); using var scope = _f.NewScope();
        Assert.True((await _f.Get<ISchedulingService>(scope).CreateSlotAsync(new(s.ClinicId, s.VetId, _f.Clock.Now.AddDays(2), _f.Clock.Now.AddDays(2).AddMinutes(30)))).Success);
        Assert.True((await _f.Get<IClinicDirectoryService>(scope).GetClinicAsync(s.ClinicId)).Value!.CanPublishSlots);
    }
    [Fact]
    public async Task Owner_directory_exposes_contacts_but_not_agenda_permissions()
    {
        var s = await ClinicalScenario.CreateAsync(_f); _f.CurrentUser.As(s.OwnerId, UserRole.PetOwner); using var scope = _f.NewScope(); var directory = _f.Get<IClinicDirectoryService>(scope);
        var clinic = (await directory.GetClinicAsync(s.ClinicId)).Value!; Assert.False(clinic.CanManageAppointments); Assert.False(clinic.CanPublishSlots);
        Assert.Equal(ErrorType.Forbidden, (await directory.GetVeterinariansAsync(s.ClinicId)).ErrorType);
        var foreign = await _f.SeedUserAsync(UserRole.AttendingVet); _f.CurrentUser.As(foreign, UserRole.AttendingVet);
        Assert.Empty((await directory.GetClinicsAsync()).Value!);
        Assert.Equal(ErrorType.NotFound, (await directory.GetClinicAsync(s.ClinicId)).ErrorType);
    }
    [Fact]
    public async Task Vaccination_permissions_dates_reminder_and_immutability_are_enforced()
    {
        var s = await ClinicalScenario.CreateAsync(_f); _f.CurrentUser.As(s.OwnerId, UserRole.PetOwner);
        var command = new RegisterVaccinationCommand(s.PetId, "Vacuna QA", "LOTE", "Dosis registrada", _f.Clock.Now.AddHours(-1), _f.Clock.Now.AddDays(30), null);
        using (var denied = _f.NewScope()) Assert.Equal(ErrorType.Forbidden, (await _f.Get<IVaccinationService>(denied).RegisterAsync(command)).ErrorType);
        _f.CurrentUser.As(s.VetId, UserRole.AttendingVet);
        using (var scope = _f.NewScope())
        {
            var svc = _f.Get<IVaccinationService>(scope);
            Assert.Equal(ErrorType.Validation, (await svc.RegisterAsync(command with { AppliedAt = _f.Clock.Now.AddDays(1) })).ErrorType);
            Assert.Equal(ErrorType.Validation, (await svc.RegisterAsync(command with { NextDoseAt = _f.Clock.Now.AddDays(-2) })).ErrorType);
            Assert.True((await svc.RegisterAsync(command)).Success);
        }
        _f.CurrentUser.As(s.OwnerId, UserRole.PetOwner); using var check = _f.NewScope();
        Assert.Single((await _f.Get<IVaccinationService>(check).GetByPetAsync(s.PetId)).Value!);
        Assert.Contains((await _f.Get<IReminderService>(check).GetMineAsync()).Value!, n => n.Type == ReminderService.VaccinationReminder);
        Assert.True((await _f.Get<IVetRelationshipService>(check).RevokeAsync(new(s.PetId))).Success);
        _f.CurrentUser.As(s.VetId, UserRole.AttendingVet); Assert.Equal(ErrorType.Forbidden, (await _f.Get<IVaccinationService>(check).GetByPetAsync(s.PetId)).ErrorType);
        var db = _f.Get<AppDbContext>(check); (await db.Vaccinations.SingleAsync()).Vaccine = "Intento de sobrescritura";
        await Assert.ThrowsAsync<VetPlatform.Domain.Exceptions.BusinessRuleViolationException>(() => db.SaveChangesAsync());
    }
    [Fact]
    public async Task Clinic_membership_cannot_promote_an_owner_into_a_veterinarian()
    {
        var s = await ClinicalScenario.CreateAsync(_f); _f.CurrentUser.As(s.AdminId, UserRole.PlatformAdmin); using var scope = _f.NewScope();
        Assert.Equal(ErrorType.Validation, (await _f.Get<IClinicService>(scope).AddMemberAsync(new(s.ClinicId, s.OwnerId))).ErrorType);
    }
    [Fact]
    public async Task Suspended_veterinarian_loses_clinical_access_even_with_old_role_claims()
    {
        var s = await ClinicalScenario.CreateAsync(_f);
        using (var update = _f.NewScope()) { var db = _f.Get<AppDbContext>(update); (await db.Users.SingleAsync(u => u.Id == s.VetId)).IsSuspended = true; await db.SaveChangesAsync(); }
        _f.CurrentUser.As(s.VetId, UserRole.AttendingVet); using var scope = _f.NewScope();
        Assert.Equal(ErrorType.Forbidden, (await _f.Get<IClinicalService>(scope).GetHistoryAsync(s.PetId)).ErrorType);
        Assert.Equal(ErrorType.Forbidden, (await _f.Get<IVaccinationService>(scope).RegisterAsync(new(s.PetId, "Vacuna", null, null, _f.Clock.Now, null, null))).ErrorType);
    }
}
