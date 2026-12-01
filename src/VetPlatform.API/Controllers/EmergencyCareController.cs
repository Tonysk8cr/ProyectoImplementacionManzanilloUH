using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetPlatform.API.ViewModels;
using VetPlatform.Application.Common;
using VetPlatform.Application.Features.Emergency;

namespace VetPlatform.API.Controllers;

/// <summary>Feature #13 Emergencias (PBIs E1–E3): identificar mascota, acceso temporal y atención de urgencia.
/// La verificación del veterinario se comprueba en <see cref="IEmergencyService"/> contra la base, no en la cookie.</summary>
[Authorize(Roles = "EmergencyVet")]
public class EmergencyCareController(IEmergencyService emergency, TimeProvider time) : MvcControllerBase
{
    private static readonly TimeSpan CostaRicaOffset = TimeSpan.FromHours(-6);

    [HttpGet]
    public async Task<IActionResult> Index(string? code, CancellationToken ct)
    {
        var model = new EmergencyLookupViewModel { Code = code?.Trim() };
        ModelState.Clear(); // Reason is only validated on POST
        if (string.IsNullOrEmpty(model.Code)) return View(model);
        var pet = await emergency.ResolvePetAsync(model.Code, ct);
        if (pet.Success) model.Pet = pet.Value;
        else { AddErrors(pet); Response.StatusCode = 404; }
        return View(model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestAccess(string code, [Bind("Reason")] EmergencyLookupViewModel model, CancellationToken ct)
    {
        var pet = await emergency.ResolvePetAsync(code ?? "", ct);
        if (!pet.Success) return NotFound();
        model.Code = code; model.Pet = pet.Value;
        if (!ModelState.IsValid) { Response.StatusCode = 400; return View(nameof(Index), model); }
        var result = await emergency.RequestAccessAsync(new RequestEmergencyAccessCommand(pet.Value!.PetId, CurrentUserId!.Value, model.Reason!), ct);
        if (!result.Success)
        {
            AddErrors(result);
            Response.StatusCode = result.ErrorType == ErrorType.Forbidden ? 403 : 400;
            return View(nameof(Index), model);
        }
        TempData["SuccessMessage"] = $"Acceso urgente concedido hasta {result.Value!.ExpiresAt.ToOffset(CostaRicaOffset):dd/MM/yyyy HH:mm}. Se notificó al propietario.";
        return RedirectToAction(nameof(Attend), new { id = result.Value.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Attend(Guid id, CancellationToken ct)
    {
        var model = new EmergencyAttendanceViewModel { AttendanceDate = time.GetUtcNow().ToOffset(CostaRicaOffset).DateTime };
        ModelState.Clear();
        return await LoadAsync(id, model, ct) ?? View(model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Attend(Guid id, [Bind("AttendanceDate,Findings,Actions,Instructions")] EmergencyAttendanceViewModel model, CancellationToken ct)
    {
        if (await LoadAsync(id, model, ct) is { } notFound) return notFound;
        if (model.AttendanceDate is { } local && new DateTimeOffset(local, CostaRicaOffset) > time.GetUtcNow().AddMinutes(5))
            ModelState.AddModelError(nameof(model.AttendanceDate), "La fecha de atención no puede estar en el futuro.");
        if (!ModelState.IsValid) { Response.StatusCode = 400; return View(model); }
        var result = await emergency.RegisterAttendanceAsync(new RegisterEmergencyAttendanceCommand(id,
            new DateTimeOffset(model.AttendanceDate!.Value, CostaRicaOffset), model.Findings!, model.Actions!, model.Instructions), ct);
        if (!result.Success)
        {
            AddErrors(result);
            Response.StatusCode = result.ErrorType == ErrorType.Forbidden ? 403 : 400;
            await LoadAsync(id, model, ct); // refresh status (e.g. now Expired)
            return View(model);
        }
        TempData["SuccessMessage"] = "Atención de urgencia registrada. Se notificó al propietario y al veterinario regente.";
        return RedirectToAction("Details", "Pets", new { id = model.Access!.PetId });
    }

    private async Task<IActionResult?> LoadAsync(Guid id, EmergencyAttendanceViewModel model, CancellationToken ct)
    {
        var access = await emergency.GetAccessAsync(id, ct);
        if (!access.Success) return NotFound();
        model.Access = access.Value;
        model.Pet = (await emergency.ResolvePetAsync(access.Value!.PetId.ToString(), ct)).Value;
        return null;
    }
}
