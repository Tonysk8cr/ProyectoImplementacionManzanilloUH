using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetPlatform.API.ViewModels;
using VetPlatform.Application.Common;
using VetPlatform.Application.Features.Identity;
using VetPlatform.Application.Features.Marketplace;
using VetPlatform.Domain.Enums;

namespace VetPlatform.API.Controllers;

/// <summary>Feature #16, PBI M1: el administrador de la plataforma da de alta tiendas y las suspende o reactiva.</summary>
[Authorize(Roles = "PlatformAdmin")]
public class StoreAdministrationController(IMarketplaceService market, IAuthService auth, IUnitOfWork uow) : MvcControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct) => View((await market.GetStoresAsync(ct)).Value);

    [HttpGet]
    public IActionResult Create() => View(new CreateStoreViewModel());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind("StoreName,Address,OperatorFullName,OperatorEmail,OperatorPassword")] CreateStoreViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid) { Response.StatusCode = 400; return View(model); }
        try
        {
            // Cuenta del operador + tienda en una sola transacción: si algo falla no queda un operador sin tienda.
            await uow.ExecuteInTransactionAsync(async () =>
            {
                var registered = await auth.RegisterAsync(new(model.OperatorEmail, model.OperatorPassword, model.OperatorFullName, UserRole.StoreOperator), ct);
                if (!registered.Success) throw new Rollback(registered.ErrorType, registered.Errors);
                var verified = await auth.VerifyAsync(registered.Value!.Id, ct);
                if (!verified.Success) throw new Rollback(verified.ErrorType, verified.Errors);
                var store = await market.CreateStoreAsync(new(model.StoreName, registered.Value.Id, model.Address ?? ""), ct);
                if (!store.Success) throw new Rollback(store.ErrorType, store.Errors);
                return store.Value!;
            }, ct);
        }
        catch (Rollback ex)
        {
            foreach (var error in ex.Errors) ModelState.AddModelError(string.Empty, error);
            Response.StatusCode = StatusFor(ex.Type);
            return View(model);
        }
        TempData["SuccessMessage"] = $"Tienda «{model.StoreName}» creada. El operador ya puede iniciar sesión con {model.OperatorEmail}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetStatus(Guid id, StoreStatus status, CancellationToken ct)
    {
        var result = await market.SetStoreStatusAsync(new(id, status), ct);
        if (!result.Success) return StatusCode(StatusFor(result.ErrorType));
        TempData["SuccessMessage"] = status == StoreStatus.Suspended
            ? $"Tienda «{result.Value!.Name}» suspendida: ya no aparece en el catálogo ni recibe pedidos."
            : $"Tienda «{result.Value!.Name}» reactivada.";
        return RedirectToAction(nameof(Index));
    }

    private sealed class Rollback(ErrorType type, IReadOnlyList<string> errors) : Exception
    {
        public ErrorType Type { get; } = type;
        public IReadOnlyList<string> Errors { get; } = errors;
    }
}
