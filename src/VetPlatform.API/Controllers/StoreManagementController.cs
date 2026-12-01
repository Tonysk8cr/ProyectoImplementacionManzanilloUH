using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetPlatform.API.ViewModels;
using VetPlatform.Application.Features.Marketplace;

namespace VetPlatform.API.Controllers;

/// <summary>Feature #16, PBIs M2 (productos) y M3 (inventario). El servicio rechaza cualquier producto de otra tienda.</summary>
[Authorize(Roles = "StoreOperator")]
public class StoreManagementController(IMarketplaceService market) : MvcControllerBase
{
    /// <summary>Solo tiendas que opera el usuario; cualquier otro id responde 404.</summary>
    private async Task<StoreDto?> OwnStoreAsync(Guid storeId, CancellationToken ct) =>
        (await market.GetStoresAsync(ct)).Value?.FirstOrDefault(s => s.Id == storeId);

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var stores = (await market.GetStoresAsync(ct)).Value ?? [];
        return stores.Count == 1 ? RedirectToAction(nameof(Products), new { storeId = stores[0].Id }) : View(stores);
    }

    [HttpGet]
    public async Task<IActionResult> Products(Guid storeId, CancellationToken ct)
    {
        if (await OwnStoreAsync(storeId, ct) is not { } store) return NotFound();
        var products = await market.GetProductsAsync(storeId, ct);
        return View(new StoreProductsViewModel { Store = store, Products = products.Value ?? [] });
    }

    [HttpGet]
    public async Task<IActionResult> CreateProduct(Guid storeId, CancellationToken ct)
    {
        if (await OwnStoreAsync(storeId, ct) is not { } store) return NotFound();
        return View("ProductForm", new ProductFormViewModel { StoreId = store.Id, StoreName = store.Name });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateProduct(Guid storeId, [Bind("Name,Description,Price")] ProductFormViewModel model, CancellationToken ct)
    {
        if (await OwnStoreAsync(storeId, ct) is not { } store) return NotFound();
        model.StoreId = store.Id; model.StoreName = store.Name;
        if (!ModelState.IsValid) { Response.StatusCode = 400; return View("ProductForm", model); }
        var result = await market.CreateProductAsync(new(storeId, model.Name, model.Description, model.ParsedPrice()), ct);
        if (!result.Success) { AddErrors(result); Response.StatusCode = StatusFor(result.ErrorType); return View("ProductForm", model); }
        TempData["SuccessMessage"] = $"Producto «{result.Value!.Name}» creado como borrador. Registra inventario y publícalo para que los propietarios lo vean.";
        return RedirectToAction(nameof(Inventory), new { id = result.Value.Id });
    }

    [HttpGet]
    public async Task<IActionResult> EditProduct(Guid id, CancellationToken ct)
    {
        var product = await market.GetProductAsync(id, ct);
        if (!product.Success) return NotFound();
        var p = product.Value!;
        return View("ProductForm", new ProductFormViewModel { StoreId = p.StoreId, ProductId = p.Id, StoreName = (await OwnStoreAsync(p.StoreId, ct))?.Name,
            Name = p.Name, Description = p.Description, Price = p.Price.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditProduct(Guid id, [Bind("Name,Description,Price")] ProductFormViewModel model, CancellationToken ct)
    {
        var product = await market.GetProductAsync(id, ct);
        if (!product.Success) return NotFound();
        model.ProductId = id; model.StoreId = product.Value!.StoreId; model.StoreName = (await OwnStoreAsync(model.StoreId, ct))?.Name;
        if (!ModelState.IsValid) { Response.StatusCode = 400; return View("ProductForm", model); }
        var result = await market.UpdateProductAsync(new(id, model.Name, model.Description, model.ParsedPrice()), ct);
        if (!result.Success) { AddErrors(result); Response.StatusCode = StatusFor(result.ErrorType); return View("ProductForm", model); }
        TempData["SuccessMessage"] = "Producto actualizado. Los pedidos ya hechos conservan el precio con que se compraron.";
        return RedirectToAction(nameof(Products), new { storeId = model.StoreId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Publish(Guid id, bool publish, CancellationToken ct)
    {
        var result = publish ? await market.PublishProductAsync(new(id), ct) : await market.UnpublishProductAsync(new(id), ct);
        if (!result.Success) return NotFound();
        TempData["SuccessMessage"] = publish ? $"«{result.Value!.Name}» publicado en el catálogo." : $"«{result.Value!.Name}» retirado del catálogo.";
        return RedirectToAction(nameof(Products), new { storeId = result.Value.StoreId });
    }

    [HttpGet]
    public async Task<IActionResult> Inventory(Guid id, CancellationToken ct)
    {
        var model = new InventoryViewModel();
        return await LoadInventoryAsync(id, model, ct) ?? View(model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Inventory(Guid id, [Bind("Quantity,Reason")] InventoryViewModel model, CancellationToken ct)
    {
        if (await LoadInventoryAsync(id, model, ct) is { } notFound) return notFound;
        if (model.Quantity == 0) ModelState.AddModelError(nameof(model.Quantity), "La cantidad no puede ser cero.");
        if (!ModelState.IsValid) { Response.StatusCode = 400; return View(model); }
        var result = await market.RegisterInventoryMovementAsync(new(id, model.Quantity!.Value, model.Reason!), ct);
        if (!result.Success) { AddErrors(result); Response.StatusCode = StatusFor(result.ErrorType); return View(model); }
        TempData["SuccessMessage"] = $"Movimiento registrado. Disponible para la venta: {result.Value!.AvailableStock} unidad(es).";
        return RedirectToAction(nameof(Inventory), new { id });
    }

    private async Task<IActionResult?> LoadInventoryAsync(Guid id, InventoryViewModel model, CancellationToken ct)
    {
        var product = await market.GetProductAsync(id, ct);
        if (!product.Success) return NotFound();
        model.Product = product.Value;
        model.Movements = (await market.GetInventoryMovementsAsync(id, ct)).Value ?? [];
        return null;
    }
}
