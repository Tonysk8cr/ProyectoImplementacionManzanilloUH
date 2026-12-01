using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetPlatform.Application.Features.Scheduling;
using VetPlatform.API.ViewModels;
namespace VetPlatform.API.Controllers;

[Authorize(Roles = "PetOwner")]
public class MyAppointmentsController(IAppointmentOperationsService operations, ISchedulingService scheduling, TimeProvider time) : MvcControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var result = await operations.GetMineAsync(ct);
        if (!result.Success) return Forbid();
        return View(result.Value);
    }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken ct)
    {
        var result = await operations.CancelAsync(id, ct);
        if (result.Success) { TempData["SuccessMessage"] = "Cita cancelada y horario liberado."; return RedirectToAction(nameof(Index)); }
        AddErrors(result); var list = await operations.GetMineAsync(ct); return View("Index", list.Value);
    }
    [HttpGet]
    public async Task<IActionResult> Reschedule(Guid id, CancellationToken ct)
    {
        var model = await BuildAsync(id, ct); return model == null ? NotFound() : View(model);
    }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Reschedule(Guid id, Guid? slotId, CancellationToken ct)
    {
        if (slotId.HasValue)
        {
            var result = await operations.RescheduleAsync(id, slotId.Value, ct);
            if (result.Success) { TempData["SuccessMessage"] = "Cita reprogramada. Se actualizaron sus recordatorios."; return RedirectToAction(nameof(Index)); }
            AddErrors(result);
        }
        else ModelState.AddModelError("slotId", "Selecciona un horario.");
        var model = await BuildAsync(id, ct); return model == null ? NotFound() : View(model);
    }
    private async Task<RescheduleViewModel?> BuildAsync(Guid id, CancellationToken ct)
    {
        var mine = await operations.GetMineAsync(ct); var appointment = mine.Value?.FirstOrDefault(a => a.Id == id);
        if (appointment == null) return null;
        var free = await scheduling.GetAvailabilityAsync(appointment.ClinicId, null, null, ct);
        return new RescheduleViewModel(appointment, free.Value ?? Array.Empty<AvailabilitySlotDto>(), appointment.Status == "Booked" && appointment.StartTime > time.GetUtcNow());
    }
}
