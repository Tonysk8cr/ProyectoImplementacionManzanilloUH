using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetPlatform.Application.Features.Marketplace;

namespace VetPlatform.API.Controllers;

/// <summary>Feature #16, PBI M6: el propietario sigue sus pedidos y cancela los que siguen pendientes.</summary>
[Authorize(Roles = "PetOwner")]
public class MyOrdersController(IMarketplaceService market) : MvcControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct) => View((await market.GetMyOrdersAsync(ct)).Value);

    [HttpGet]
    public async Task<IActionResult> Details(Guid id, CancellationToken ct) => await LoadAsync(id, ct) is { } order ? View(order) : NotFound();

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken ct)
    {
        var result = await market.CancelMyOrderAsync(new(id), ct);
        if (result.Success)
        {
            TempData["SuccessMessage"] = "Pedido cancelado. Se avisó a la tienda.";
            return RedirectToAction(nameof(Details), new { id });
        }
        if (await LoadAsync(id, ct) is not { } order) return NotFound();
        AddErrors(result);
        Response.StatusCode = StatusFor(result.ErrorType);
        return View(nameof(Details), order);
    }

    /// <summary>Solo pedidos propios: el id de otro comprador responde 404.</summary>
    private async Task<OrderDto?> LoadAsync(Guid id, CancellationToken ct)
    {
        var order = await market.GetOrderAsync(id, ct);
        return order.Success && order.Value!.BuyerUserId == CurrentUserId ? order.Value : null;
    }
}
