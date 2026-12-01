using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetPlatform.API.ViewModels;
using VetPlatform.Application.Common;
using VetPlatform.Application.Features.Clinical;
using VetPlatform.Infrastructure.Services;
namespace VetPlatform.API.Controllers;

[Authorize(Roles = "AttendingVet")]
public class ClinicalCareController(IClinicalService clinical, ClinicalAccessGuard guard, ICurrentUserService user, TimeProvider time) : MvcControllerBase
{
    private Task<bool> CanWrite(Guid petId, CancellationToken ct) => guard.CanWriteAsAttendingVetAsync(petId, user.UserId!.Value, user.Roles, ct);
    [HttpGet]
    public async Task<IActionResult> Create(Guid petId, CancellationToken ct)
    {
        if (!await CanWrite(petId, ct)) return Forbid();
        var pet = await clinical.GetPetAsync(petId, ct); if (!pet.Success) return NotFound();
        return View(new ConsultationFormViewModel { PetId = petId, PetName = pet.Value!.Name, AttendedAt = time.GetUtcNow().ToOffset(TimeSpan.FromHours(-6)).DateTime });
    }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Guid petId, [Bind("AttendedAt,Notes,Instructions")] ConsultationFormViewModel model, CancellationToken ct)
    {
        if (!await CanWrite(petId, ct)) return Forbid();
        var pet = await clinical.GetPetAsync(petId, ct); if (!pet.Success) return NotFound(); model.PetId = petId; model.PetName = pet.Value!.Name;
        if (!ClinicalLocalTime.TryUtc(model.AttendedAt, out var at)) ModelState.AddModelError(nameof(model.AttendedAt), "Indica una fecha válida.");
        if (ModelState.IsValid)
        {
            var history = await clinical.GetHistoryAsync(petId, ct); if (!history.Success) return NotFound();
            var result = await clinical.RegisterConsultationAsync(new(history.Value!.Id, user.UserId!.Value, at, model.Notes, model.Instructions), ct);
            if (result.Success) { TempData["SuccessMessage"] = "Atención registrada en el expediente."; return RedirectToAction("Consultation", "Pets", new { id = petId, consultationId = result.Value!.Id }); }
            AddErrors(result);
        }
        return View(model);
    }
    [HttpGet]
    public async Task<IActionResult> Prescription(Guid petId, Guid consultationId, CancellationToken ct)
    {
        if (!await CanWrite(petId, ct)) return Forbid();
        if (!(await clinical.GetPetConsultationAsync(petId, consultationId, ct)).Success) return NotFound();
        return View(new PrescriptionFormViewModel { PetId = petId, ConsultationId = consultationId });
    }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Prescription(Guid petId, Guid consultationId, [Bind("Medication,Dosage,Route,Frequency,DurationDays")] PrescriptionFormViewModel model, CancellationToken ct)
    {
        if (!await CanWrite(petId, ct)) return Forbid(); if (!(await clinical.GetPetConsultationAsync(petId, consultationId, ct)).Success) return NotFound();
        model.PetId = petId; model.ConsultationId = consultationId;
        if (ModelState.IsValid)
        {
            var result = await clinical.RegisterPrescriptionAsync(new(consultationId, model.Medication, model.Dosage, model.Route, model.Frequency, model.DurationDays), ct);
            if (result.Success) { TempData["SuccessMessage"] = "Receta registrada."; return RedirectToAction("Consultation", "Pets", new { id = petId, consultationId }); }
            AddErrors(result);
        }
        return View(model);
    }
    [HttpGet]
    public async Task<IActionResult> Addendum(Guid petId, Guid consultationId, CancellationToken ct)
    {
        if (!await CanWrite(petId, ct)) return Forbid(); if (!(await clinical.GetPetConsultationAsync(petId, consultationId, ct)).Success) return NotFound();
        return View(new AddendumFormViewModel { PetId = petId, ConsultationId = consultationId });
    }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Addendum(Guid petId, Guid consultationId, [Bind("Reason,Content")] AddendumFormViewModel model, CancellationToken ct)
    {
        if (!await CanWrite(petId, ct)) return Forbid(); if (!(await clinical.GetPetConsultationAsync(petId, consultationId, ct)).Success) return NotFound();
        model.PetId = petId; model.ConsultationId = consultationId;
        if (ModelState.IsValid)
        {
            var result = await clinical.AddAddendumAsync(new(consultationId, model.Reason, model.Content), ct);
            if (result.Success) { TempData["SuccessMessage"] = "Adenda incorporada sin modificar la atención original."; return RedirectToAction("Consultation", "Pets", new { id = petId, consultationId }); }
            AddErrors(result);
        }
        return View(model);
    }
}
