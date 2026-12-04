using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetPlatform.API.ViewModels;
using VetPlatform.Application.Features.Clinical;
using VetPlatform.Domain.Enums;

namespace VetPlatform.API.Controllers;

/// <summary>
/// Flujo Sprint 1 del propietario: lista de mascotas (PBI-01), registro de mascota (PBI-02/PBI-03)
/// y detalle con historial clínico (PBI-04). Historial de consultas del paciente para el médico veterinario.
/// </summary>
[Authorize]
public class PetsController : MvcControllerBase
{
    private readonly IClinicalService _clinical;
    private readonly ILogger<PetsController> _logger;

    public PetsController(IClinicalService clinical, ILogger<PetsController> logger)
    {
        _clinical = clinical;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var result = await _clinical.GetMyPetsAsync(ct);
        if (!result.Success)
        {
            AddErrors(result);
            return View(Array.Empty<PetDto>());
        }

        return View(result.Value);
    }

    [HttpGet]
    public IActionResult Create() => View(new PetViewModel());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(PetViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var ownerId = CurrentUserId;
        if (ownerId is null)
        {
            return RedirectToAction(nameof(AccountController.Login), "Account");
        }

        var result = await _clinical.CreatePetAsync(
            new CreatePetCommand(ownerId.Value, model.Name, model.Species, model.Breed, model.BirthDate), ct);

        if (!result.Success)
        {
            AddErrors(result);
            return View(model);
        }

        var pet = result.Value;
        if (pet is null)
        {
            ModelState.AddModelError(string.Empty, "No se pudo registrar la mascota. Inténtalo de nuevo.");
            return View(model);
        }

        _logger.LogInformation("Mascota {PetId} registrada por el usuario {UserId}",
            pet.Id, ownerId);

        TempData["SuccessMessage"] = $"Mascota \"{pet.Name}\" registrada correctamente.";
        return RedirectToAction(nameof(Details), new { id = pet.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Details(Guid id, CancellationToken ct)
    {
        var petResult = await _clinical.GetPetAsync(id, ct);
        var pet = petResult.Value;
        if (!petResult.Success || pet is null) return NotAvailable();

        var historyResult = await _clinical.GetHistoryAsync(id, ct);

        var viewModel = new PetDetailsViewModel
        {
            Pet = pet,
            History = historyResult.Value
        };

        if (!historyResult.Success)
        {
            AddErrors(historyResult);
        }

        return View(viewModel);
    }

    [HttpGet("Pets/{id:guid}/qr")]
    public async Task<IActionResult> Qr(Guid id, CancellationToken ct)
    {
        var pet = await _clinical.GetPetAsync(id, ct);
        if (!pet.Success) return NotFound();
        using var generator = new QRCoder.QRCodeGenerator();
        using var data = generator.CreateQrCode(pet.Value!.QrCode, QRCoder.QRCodeGenerator.ECCLevel.Q);
        using var image = new QRCoder.SvgQRCode(data);
        Response.Headers.CacheControl = "private, no-store";
        return Content(image.GetGraphic(6), "image/svg+xml");
    }

    /// <summary>Pacientes del médico veterinario (relación de regencia activa).</summary>
    [HttpGet]
    [Authorize(Roles = nameof(UserRole.AttendingVet))]
    public async Task<IActionResult> Patients(CancellationToken ct)
    {
        var result = await _clinical.GetMyPatientsAsync(ct);
        if (!result.Success)
        {
            AddErrors(result);
            return View(Array.Empty<PetDto>());
        }

        return View(result.Value);
    }

    /// <summary>F41 / PBI #109: el veterinario registra el expediente único de una mascota y lo asocia a su dueño.</summary>
    [HttpGet]
    [Authorize(Roles = nameof(UserRole.AttendingVet))]
    public IActionResult NewRecord() => View(new ClinicalRecordFormViewModel());

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = nameof(UserRole.AttendingVet))]
    public async Task<IActionResult> NewRecord(ClinicalRecordFormViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return View(model);
        }

        var result = await _clinical.RegisterClinicalRecordAsync(new RegisterClinicalRecordCommand(
            model.OwnerLookup, model.Name, model.Species, model.Breed, model.BirthDate, model.OwnerConsent), ct);
        if (!result.Success || result.Value is null)
        {
            AddErrors(result);
            Response.StatusCode = StatusFor(result.ErrorType);
            return View(model);
        }

        _logger.LogInformation("Expediente de la mascota {PetId} registrado por el veterinario {UserId}", result.Value.Id, CurrentUserId);
        TempData["SuccessMessage"] = $"Expediente de \"{result.Value.Name}\" registrado y asociado a su dueño.";
        return RedirectToAction(nameof(Details), new { id = result.Value.Id });
    }

    /// <summary>Detalle de una consulta, siempre en el contexto del paciente al que pertenece.</summary>
    [HttpGet("Pets/{id:guid}/Consultations/{consultationId:guid}")]
    public async Task<IActionResult> Consultation(Guid id, Guid consultationId, CancellationToken ct)
    {
        var petResult = await _clinical.GetPetAsync(id, ct);
        var pet = petResult.Value;
        if (!petResult.Success || pet is null) return NotAvailable();

        var result = await _clinical.GetPetConsultationAsync(id, consultationId, ct);
        if (!result.Success)
        {
            AddErrors(result);
        }

        return View(new ConsultationDetailsViewModel { Pet = pet, Consultation = result.Value });
    }

    /// <summary>Inexistente o ajena: mismo 404 y mismo mensaje, para no revelar qué mascotas existen.</summary>
    private ViewResult NotAvailable()
    {
        Response.StatusCode = StatusCodes.Status404NotFound;
        return View("NotAvailable");
    }
}
