using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetPlatform.API.ViewModels;
using VetPlatform.Application.Features.Clinical;
using VetPlatform.Application.Features.Organizations;
using VetPlatform.Domain.Enums;
using VetPlatform.Infrastructure.Data;
namespace VetPlatform.API.Controllers;

[Authorize(Roles = "PetOwner")]
public class PetVetController(AppDbContext db, IClinicalService clinical, IVetRelationshipService relationships) : MvcControllerBase
{
    private async Task<PetVetViewModel?> Build(Guid petId, CancellationToken ct)
    {
        var pet = await clinical.GetPetAsync(petId, ct); if (!pet.Success || pet.Value!.OwnerId != CurrentUserId) return null;
        var options = await (from m in db.ClinicMembers
                             join c in db.Clinics on m.ClinicId equals c.Id
                             join u in db.Users on m.UserId equals u.Id
                             where m.LeftAt == null && c.Status == ClinicStatus.Active && u.IsVerified && !u.IsSuspended && db.UserRoleAssignments.Any(r => r.UserId == u.Id && r.Role == UserRole.AttendingVet && r.RevokedAt == null)
                             orderby c.Name, u.FullName
                             select new PetVetOption(m.Id, c.Name, u.FullName)).ToListAsync(ct);
        var current = await (from r in db.AttendingVetRelationships join u in db.Users on r.VetUserId equals u.Id where r.PetId == petId && r.IsActive select u.FullName).FirstOrDefaultAsync(ct);
        return new(petId, pet.Value.Name, current, options);
    }
    [HttpGet] public async Task<IActionResult> Index(Guid petId, CancellationToken ct) { var model = await Build(petId, ct); return model == null ? NotFound() : View(model); }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Assign(Guid petId, Guid memberId, bool consent, CancellationToken ct)
    {
        var model = await Build(petId, ct); if (model == null) return NotFound();
        if (!consent) ModelState.AddModelError("consent", "Debes autorizar el acceso al expediente.");
        if (!model.Options.Any(o => o.MemberId == memberId)) ModelState.AddModelError("memberId", "Selecciona un veterinario disponible.");
        if (ModelState.IsValid)
        {
            var member = await db.ClinicMembers.AsNoTracking().SingleAsync(m => m.Id == memberId, ct);
            var result = await relationships.AssignAsync(new(petId, member.UserId, member.ClinicId), ct);
            if (result.Success) { TempData["SuccessMessage"] = "Veterinario regente actualizado. El anterior pierde su acceso de regencia."; return RedirectToAction(nameof(Index), new { petId }); }
            AddErrors(result);
        }
        return View("Index", model);
    }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Revoke(Guid petId, CancellationToken ct)
    {
        var model = await Build(petId, ct); if (model == null) return NotFound(); var result = await relationships.RevokeAsync(new(petId), ct);
        if (result.Success) { TempData["SuccessMessage"] = "Acceso del regente revocado."; return RedirectToAction(nameof(Index), new { petId }); }
        AddErrors(result); return View("Index", model);
    }
}
