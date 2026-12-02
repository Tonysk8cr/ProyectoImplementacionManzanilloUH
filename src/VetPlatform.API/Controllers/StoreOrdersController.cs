using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetPlatform.API.ViewModels;
using VetPlatform.Application.Common;
using VetPlatform.Application.Features.Marketplace;
using VetPlatform.Domain.Enums;

namespace VetPlatform.API.Controllers;

/// <summary>Feature #16, PBI M5: el operador atiende los pedidos de su tienda.</summary>
[Authorize(Roles = "StoreOperator")]
public class StoreOrdersController(IMarketplaceService market) : MvcControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(Guid storeId, CancellationToken ct)
    {
        var store = (await market.GetStoresAsync(ct)).Value?.FirstOrDefault(s => s.Id == storeId);
        var orders = await market.GetStoreOrdersAsync(storeId, ct);
        if (store == null || !orders.Success) return NotFound();
        return View(new StoreOrdersViewModel { Store = store, Orders = orders.Value! });
    }

    [HttpGet]
    public async Task<IActionResult> Details(Guid id, CancellationToken ct) => await LoadAsync(id, ct) is { } order ? View(order) : NotFound();

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Accept(Guid id, CancellationToken ct) =>
        RunAsync(id, () => market.AcceptOrderAsync(new(id), ct), "Pedido aceptado. Se notificó al comprador.", ct);

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Reject(Guid id, string? reason, CancellationToken ct) =>
        RunAsync(id, () => market.RejectOrderAsync(new(id, reason), ct), "Pedido rechazado. Se liberó el stock reservado y se notificó al comprador.", ct);

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> SetStatus(Guid id, OrderStatus status, CancellationToken ct) =>
        RunAsync(id, () => market.UpdateOrderStatusAsync(new(id, status), ct),
            $"Pedido marcado como {OrderStatusText.Label(status.ToString()).ToLowerInvariant()}. Se notificó al comprador.", ct);

    /// <summary>Solo pedidos de una tienda que opera el usuario (aunque también sea comprador).</summary>
    private async Task<OrderDto?> LoadAsync(Guid id, CancellationToken ct)
    {
        var order = await market.GetOrderAsync(id, ct);
        if (!order.Success) return null;
        var own = (await market.GetStoresAsync(ct)).Value?.Any(s => s.Id == order.Value!.StoreId) == true;
        return own ? order.Value : null;
    }

    private async Task<IActionResult> RunAsync(Guid id, Func<Task<Result<OrderDto>>> action, string success, CancellationToken ct)
    {
        if (await LoadAsync(id, ct) == null) return NotFound();
        var result = await action();
        if (!result.Success)
        {
            AddErrors(result);
            Response.StatusCode = StatusFor(result.ErrorType);
            return View(nameof(Details), await LoadAsync(id, ct));
        }
        TempData["SuccessMessage"] = success;
        return RedirectToAction(nameof(Details), new { id });
    }
}
