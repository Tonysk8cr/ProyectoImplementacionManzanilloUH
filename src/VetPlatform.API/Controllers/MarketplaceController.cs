using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetPlatform.API.ViewModels;
using VetPlatform.Application.Features.Marketplace;

namespace VetPlatform.API.Controllers;

/// <summary>Feature #16, PBI M4: el propietario recorre el catálogo de las tiendas activas y hace un pedido.</summary>
[Authorize(Roles = "PetOwner")]
public class MarketplaceController(IMarketplaceService market) : MvcControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct) => View((await market.GetStoresAsync(ct)).Value);

    [HttpGet]
    public async Task<IActionResult> Store(Guid id, CancellationToken ct)
    {
        var model = new CatalogViewModel { IdempotencyKey = Guid.NewGuid().ToString("N") };
        if (!await LoadAsync(id, model, ct)) return NotFound();
        model.Items = model.Products.Select(p => new CatalogLine { ProductId = p.Id }).ToList();
        return View(model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Order(Guid id, [Bind("Items,IdempotencyKey,Notes")] CatalogViewModel model, CancellationToken ct)
    {
        if (!await LoadAsync(id, model, ct)) return NotFound();
        var items = model.Items.Where(i => i.Quantity > 0).Select(i => new OrderItemRequest(i.ProductId, i.Quantity)).ToList();
        if (items.Count == 0) ModelState.AddModelError(string.Empty, "Indica la cantidad de al menos un producto.");
        if (!ModelState.IsValid) { Response.StatusCode = 400; return View(nameof(Store), model); }
        var result = await market.CreateOrderAsync(new(CurrentUserId!.Value, id, items, model.IdempotencyKey, model.Notes), ct);
        if (!result.Success)
        {
            AddErrors(result);
            Response.StatusCode = StatusFor(result.ErrorType);
            await LoadAsync(id, model, ct); // stock actualizado
            return View(nameof(Store), model);
        }
        TempData["SuccessMessage"] = $"Pedido enviado por {Money.Crc(result.Value!.Total)}. La tienda te notificará cuando lo acepte.";
        return RedirectToAction("Details", "MyOrders", new { id = result.Value.Id });
    }

    private async Task<bool> LoadAsync(Guid storeId, CatalogViewModel model, CancellationToken ct)
    {
        var store = await market.GetStoreAsync(storeId, ct);
        var products = await market.GetProductsAsync(storeId, ct);
        if (!store.Success || !products.Success || store.Value!.Status != "Active") return false;
        model.Store = store.Value; model.Products = products.Value!;
        return true;
    }
}
