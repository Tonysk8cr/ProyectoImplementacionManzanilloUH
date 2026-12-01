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
        if (!petResult.Success || pet is null)
        {
            AddErrors(petResult);
            return View("Index", Array.Empty<PetDto>());
        }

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

    /// <summary>Detalle de una consulta, siempre en el contexto del paciente al que pertenece.</summary>
    [HttpGet("Pets/{id:guid}/Consultations/{consultationId:guid}")]
    public async Task<IActionResult> Consultation(Guid id, Guid consultationId, CancellationToken ct)
    {
        var petResult = await _clinical.GetPetAsync(id, ct);
        var pet = petResult.Value;
        if (!petResult.Success || pet is null)
        {
            AddErrors(petResult);
            return View("Index", Array.Empty<PetDto>());
        }

        var result = await _clinical.GetPetConsultationAsync(id, consultationId, ct);
        if (!result.Success)
        {
            AddErrors(result);
        }

        return View(new ConsultationDetailsViewModel { Pet = pet, Consultation = result.Value });
    }
}
