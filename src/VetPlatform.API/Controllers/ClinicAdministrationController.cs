using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetPlatform.Application.Common;
using VetPlatform.Application.Features.Identity;
using VetPlatform.Application.Features.Organizations;
using VetPlatform.API.ViewModels;
using VetPlatform.Domain.Enums;
using VetPlatform.Infrastructure.Data;
namespace VetPlatform.API.Controllers;

[Authorize(Roles = "PlatformAdmin,ClinicAdmin")]
public class ClinicAdministrationController(AppDbContext db, IClinicService clinics, IClinicDirectoryService directory, IAuthService auth, IUnitOfWork uow) : MvcControllerBase
{
    private async Task Load(CreateClinicViewModel model, CancellationToken ct) { model.Representatives = await db.Users.Where(u => !u.IsSuspended).OrderBy(u => u.FullName).Select(u => new ClinicUserOption(u.Id, u.FullName, u.Email)).ToListAsync(ct); }
    [HttpGet, Authorize(Roles = "PlatformAdmin")] public async Task<IActionResult> Create(CancellationToken ct) { var model = new CreateClinicViewModel(); await Load(model, ct); return View(model); }
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "PlatformAdmin")]
    public async Task<IActionResult> Create([Bind("Name,RepresentativeUserId,Address,Phone")] CreateClinicViewModel model, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            var result = await clinics.CreateClinicAsync(new(model.Name, model.RepresentativeUserId!.Value, model.Address, model.Phone), ct);
            if (result.Success) { TempData["SuccessMessage"] = "Clínica registrada y administrador asignado."; return RedirectToAction("Details", "ClinicDirectory", new { id = result.Value!.Id }); }
            AddErrors(result);
        }
        await Load(model, ct); return View(model);
    }
    private async Task<ClinicMembersViewModel?> Build(Guid clinicId, CancellationToken ct)
    {
        var clinic = await directory.GetClinicAsync(clinicId, ct); if (!clinic.Success || !clinic.Value!.CanPublishSlots) return null;
        var members = await db.Users.Where(u => db.ClinicMembers.Any(m => m.ClinicId == clinicId && m.UserId == u.Id && m.LeftAt == null)).OrderBy(u => u.FullName).Select(u => new ClinicUserOption(u.Id, u.FullName, u.Email)).ToListAsync(ct);
        var candidates = await db.Users.Where(u => u.IsVerified && !u.IsSuspended && db.UserRoleAssignments.Any(r => r.UserId == u.Id && r.RevokedAt == null && (r.Role == UserRole.AttendingVet || r.Role == UserRole.EmergencyVet || r.Role == UserRole.ExternalVet)) && !db.ClinicMembers.Any(m => m.ClinicId == clinicId && m.UserId == u.Id && m.LeftAt == null)).OrderBy(u => u.FullName).Select(u => new ClinicUserOption(u.Id, u.FullName, u.Email)).ToListAsync(ct);
        return new(clinicId, clinic.Value.Name, members, candidates);
    }
    [HttpGet] public async Task<IActionResult> Members(Guid clinicId, CancellationToken ct) { var model = await Build(clinicId, ct); return model == null ? NotFound() : View(model); }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddMember(Guid clinicId, Guid userId, CancellationToken ct)
    {
        var model = await Build(clinicId, ct); if (model == null) return NotFound(); var result = await clinics.AddMemberAsync(new(clinicId, userId), ct);
        if (result.Success) { TempData["SuccessMessage"] = "Veterinario incorporado a la clínica."; return RedirectToAction(nameof(Members), new { clinicId }); }
        AddErrors(result); return View("Members", model);
    }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveMember(Guid clinicId, Guid userId, CancellationToken ct)
    {
        var model = await Build(clinicId, ct); if (model == null) return NotFound(); var result = await clinics.RemoveMemberAsync(new(clinicId, userId), ct);
        if (result.Success) { TempData["SuccessMessage"] = "Integrante retirado; sus regencias en esta clínica fueron revocadas."; return RedirectToAction(nameof(Members), new { clinicId }); }
        AddErrors(result); return View("Members", model);
    }
    [HttpGet, Authorize(Roles = "PlatformAdmin")] public IActionResult CreateVet() => View(new CreateVetViewModel());
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "PlatformAdmin")]
    public async Task<IActionResult> CreateVet([Bind("FullName,Email,Password,Verified")] CreateVetViewModel model, CancellationToken ct)
    {
        if (!model.Verified) ModelState.AddModelError(nameof(model.Verified), "Confirma la verificación profesional antes de habilitar al veterinario.");
        if (ModelState.IsValid)
        {
            var result = await uow.ExecuteInTransactionAsync(async () =>
            {
                var registered = await auth.RegisterAsync(new(model.Email, model.Password, model.FullName, UserRole.AttendingVet), ct);
                if (!registered.Success) return registered;
                return await auth.VerifyAsync(registered.Value!.Id, ct);
            }, ct);
            if (result.Success) { TempData["SuccessMessage"] = "Veterinario registrado y verificado. Ahora puedes asignarlo a una clínica."; return RedirectToAction("Index", "ClinicDirectory"); }
            AddErrors(result);
        }
        return View(model);
    }
}
