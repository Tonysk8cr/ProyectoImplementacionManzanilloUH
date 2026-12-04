using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetPlatform.API.ViewModels;
using VetPlatform.Application.Common;
using VetPlatform.Application.Features.Organizations;
using VetPlatform.Application.Features.Scheduling;
using VetPlatform.Domain.Enums;

namespace VetPlatform.API.Controllers;

[Authorize, Route("Clinics")]
public class ClinicDirectoryController(IClinicDirectoryService clinics, ISchedulingService scheduling) : MvcControllerBase
{
    /// <summary>F106 / PBI #21: búsqueda por nombre o ubicación, servicio y horarios disponibles. Un valor inválido se ignora (CA05).</summary>
    [HttpGet("")]
    public async Task<IActionResult> Index([FromQuery] string? q, [FromQuery] VetServiceType? service, [FromQuery] bool disponible, [FromQuery] int page = 1, CancellationToken ct = default)
    {
        if (service is { } s && !Enum.IsDefined(s)) service = null;
        var result = await clinics.SearchAsync(new(q, service, disponible, page), ct);
        if (!result.Success) return Forbid();
        return View(new ClinicSearchViewModel { Q = q?.Trim() is { Length: > 0 } t ? t[..Math.Min(t.Length, ClinicSearchQuery.MaxTextLength)] : null, Service = service, Disponible = disponible, Results = result.Value! });
    }

    /// <summary>F106 / PBI #25: perfil de la clínica. Inexistente o no disponible → 404 con mensaje y regreso.</summary>
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Details(Guid id, CancellationToken ct)
    {
        var model = new ClinicPageViewModel();
        if (!await PopulateAsync(id, model, ct)) return NotAvailable();
        return View(model);
    }

    [HttpPost("{clinicId:guid}/availability"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Publish(Guid clinicId, [Bind("VetUserId,StartTime,EndTime")] ClinicPageViewModel model, CancellationToken ct)
    {
        if (!await PopulateAsync(clinicId, model, ct)) return NotAvailable();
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

    [HttpGet("{id:guid}/profile")]
    public async Task<IActionResult> EditProfile(Guid id, CancellationToken ct)
    {
        var profile = await clinics.GetProfileAsync(id, ct);
        if (!profile.Success) return NotAvailable();
        if (!profile.Value!.CanEditProfile) return Forbid();
        var p = profile.Value;
        var hours = p.Hours.ToDictionary(h => h.Day);
        return View(new ClinicProfileFormViewModel
        {
            ClinicName = p.Clinic.Name, Email = p.Email, Phone = p.Clinic.Phone, Address = p.Clinic.Address, Services = p.Services.ToList(),
            Days = ClinicDisplay.Week.Select(d => hours.TryGetValue(d, out var h)
                ? new OpeningDayInput { Day = d, Open = true, Opens = h.Opens, Closes = h.Closes }
                : new OpeningDayInput { Day = d }).ToList(),
        });
    }

    [HttpPost("{id:guid}/profile"), ValidateAntiForgeryToken]
    public async Task<IActionResult> EditProfile(Guid id, [Bind("Email,Phone,Address,Days,Services")] ClinicProfileFormViewModel model, CancellationToken ct)
    {
        var profile = await clinics.GetProfileAsync(id, ct);
        if (!profile.Success) return NotAvailable();
        if (!profile.Value!.CanEditProfile)
        {
            // El servicio rechaza y audita el intento (Denied); con cookie, Forbid() es un 302 que el AuditMiddleware no ve.
            await clinics.UpdateProfileAsync(new(id, null, "", "", Array.Empty<OpeningHoursDto>(), Array.Empty<VetServiceType>()), ct);
            return Forbid();
        }
        model.ClinicName = profile.Value.Clinic.Name;
        // Siempre 7 filas, en orden; un día marcado sin horas se reporta en vez de descartarse.
        var posted = model.Days.Where(d => Enum.IsDefined(d.Day)).GroupBy(d => d.Day).ToDictionary(g => g.Key, g => g.First());
        model.Days = ClinicDisplay.Week.Select(d => posted.GetValueOrDefault(d) ?? new OpeningDayInput { Day = d }).ToList();
        if (model.Days.Any(d => d.Open && (d.Opens == null || d.Closes == null)))
            ModelState.AddModelError(string.Empty, "Indica la hora de apertura y de cierre de cada día abierto.");
        if (!ModelState.IsValid) { Response.StatusCode = 400; return View(model); }

        var result = await clinics.UpdateProfileAsync(new(id, model.Email, model.Phone ?? "", model.Address ?? "",
            model.Days.Where(d => d.Open).Select(d => new OpeningHoursDto(d.Day, d.Opens!.Value, d.Closes!.Value)).ToList(), model.Services.Distinct().ToList()), ct);
        if (result.Success)
        {
            TempData["SuccessMessage"] = "Perfil de la clínica actualizado.";
            return RedirectToAction(nameof(Details), new { id });
        }
        if (result.ErrorType == ErrorType.Forbidden) return Forbid();
        AddErrors(result);
        Response.StatusCode = StatusFor(result.ErrorType);
        return View(model);
    }

    private ViewResult NotAvailable()
    {
        Response.StatusCode = StatusCodes.Status404NotFound;
        return View("NotAvailable");
    }

    private async Task<bool> PopulateAsync(Guid id, ClinicPageViewModel model, CancellationToken ct)
    {
        var profile = await clinics.GetProfileAsync(id, ct);
        if (!profile.Success) return false;
        model.Profile = profile.Value!;
        model.Clinic = profile.Value!.Clinic;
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
