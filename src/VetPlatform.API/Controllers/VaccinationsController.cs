using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetPlatform.Application.Common;
using VetPlatform.Application.Features.Clinical;
using VetPlatform.Infrastructure.Services;
using VetPlatform.API.ViewModels;
namespace VetPlatform.API.Controllers;

[Authorize]
public class VaccinationsController(IVaccinationService vaccinations, IClinicalService clinical, ClinicalAccessGuard guard, ICurrentUserService user, TimeProvider time) : MvcControllerBase
{
    private Task<bool> CanWrite(Guid petId, CancellationToken ct) => guard.CanWriteAsAttendingVetAsync(petId, user.UserId!.Value, user.Roles, ct);
    [HttpGet]
    public async Task<IActionResult> Index(Guid petId, CancellationToken ct)
    {
        var pet = await clinical.GetPetAsync(petId, ct); if (!pet.Success) return NotFound();
        var list = await vaccinations.GetByPetAsync(petId, ct); if (!list.Success) return Forbid();
        return View(new VaccinationListViewModel(pet.Value!, list.Value!, await CanWrite(petId, ct)));
    }
    [HttpGet, Authorize(Roles = "AttendingVet")]
    public async Task<IActionResult> Create(Guid petId, CancellationToken ct)
    {
        if (!await CanWrite(petId, ct)) return Forbid();
        var pet = await clinical.GetPetAsync(petId, ct); if (!pet.Success) return NotFound();
        return View(new VaccinationFormViewModel { PetId = petId, PetName = pet.Value!.Name, AppliedAt = time.GetUtcNow().ToOffset(TimeSpan.FromHours(-6)).DateTime });
    }
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "AttendingVet")]
    public async Task<IActionResult> Create(Guid petId, [Bind("Vaccine,Batch,Dose,AppliedAt,NextDoseAt,Notes")] VaccinationFormViewModel model, CancellationToken ct)
    {
        if (!await CanWrite(petId, ct)) return Forbid();
        var pet = await clinical.GetPetAsync(petId, ct); if (!pet.Success) return NotFound();
        model.PetId = petId; model.PetName = pet.Value!.Name;
        if (!ClinicalLocalTime.TryUtc(model.AppliedAt, out var applied)) ModelState.AddModelError(nameof(model.AppliedAt), "Indica una fecha de aplicación válida.");
        DateTimeOffset? next = null;
        if (model.NextDoseAt.HasValue) { if (ClinicalLocalTime.TryUtc(model.NextDoseAt, out var at)) next = at; else ModelState.AddModelError(nameof(model.NextDoseAt), "Indica una fecha válida para la próxima dosis."); }
        if (ModelState.IsValid)
        {
            var result = await vaccinations.RegisterAsync(new(petId, model.Vaccine, model.Batch, model.Dose, applied, next, model.Notes), ct);
            if (result.Success) { TempData["SuccessMessage"] = "Vacuna registrada en el expediente."; return RedirectToAction(nameof(Index), new { petId }); }
            AddErrors(result);
        }
        return View(model);
    }
}
