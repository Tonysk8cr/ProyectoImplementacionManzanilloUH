using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetPlatform.API.ViewModels;
using VetPlatform.Application.Features.Organizations;
using VetPlatform.Application.Features.Scheduling;

namespace VetPlatform.API.Controllers;

[Authorize, Route("Clinics")]
public class ClinicDirectoryController(IClinicDirectoryService clinics, ISchedulingService scheduling) : MvcControllerBase
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, CancellationToken ct)
    {
        var result = await clinics.GetClinicsAsync(ct);
        if (!result.Success) return Forbid();
        ViewData["Search"] = q;
        var list = result.Value!;
        if (!string.IsNullOrWhiteSpace(q)) list = list.Where(c => System.Globalization.CultureInfo.CurrentCulture.CompareInfo.IndexOf(c.Name + " " + c.Address, q.Trim(), System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0).ToList();
        return View(list);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Details(Guid id, CancellationToken ct)
    {
        var model = new ClinicPageViewModel();
        if (!await PopulateAsync(id, model, ct)) return NotFound();
        return View(model);
    }

    [HttpPost("{clinicId:guid}/availability"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Publish(Guid clinicId, [Bind("VetUserId,StartTime,EndTime")] ClinicPageViewModel model, CancellationToken ct)
    {
        if (!await PopulateAsync(clinicId, model, ct)) return NotFound();
        if (!model.Clinic.CanPublishSlots) return Forbid();
        if (ModelState.IsValid)
        {
            DateTimeOffset start, end;
            try
            {
                start = new DateTimeOffset(DateTime.SpecifyKind(model.StartTime!.Value, DateTimeKind.Unspecified), TimeSpan.FromHours(-6));
                end = new DateTimeOffset(DateTime.SpecifyKind(model.EndTime!.Value, DateTimeKind.Unspecified), TimeSpan.FromHours(-6));
            }
            catch (ArgumentException)
            {
                ModelState.AddModelError(string.Empty, "Indica fechas y horas válidas.");
                return View("Details", model);
            }
            var result = await scheduling.CreateSlotAsync(new(clinicId, model.VetUserId!.Value, start.ToUniversalTime(), end.ToUniversalTime()), ct);
            if (result.Success)
            {
                TempData["SuccessMessage"] = "Horario publicado. Ya está disponible para reservar en esta clínica.";
                return RedirectToAction(nameof(Details), new { id = clinicId });
            }
            AddErrors(result);
        }
        return View("Details", model);
    }

    private async Task<bool> PopulateAsync(Guid id, ClinicPageViewModel model, CancellationToken ct)
    {
        var clinic = await clinics.GetClinicAsync(id, ct);
        if (!clinic.Success) return false;
        model.Clinic = clinic.Value!;
        var slots = await scheduling.GetAvailabilityAsync(id, null, null, ct);
        if (slots.Success) model.Slots = slots.Value!; else AddErrors(slots);
        if (model.Clinic.CanPublishSlots)
        {
            var vets = await clinics.GetVeterinariansAsync(id, ct);
            if (vets.Success) model.Veterinarians = vets.Value!; else AddErrors(vets);
        }
        return true;
    }
}
