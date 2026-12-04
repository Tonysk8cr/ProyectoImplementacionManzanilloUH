using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using VetPlatform.Application.Common;
using VetPlatform.Application.Features.Marketplace;
using VetPlatform.Domain.Enums;
using VetPlatform.Infrastructure.Data;
using Xunit;

namespace VetPlatform.Application.Tests;

/// <summary>Feature #16 Marketplace, PBIs M1–M6: reglas y autorización del servicio, un test por criterio.</summary>
public class F16MarketplaceServiceTests : IDisposable
{
    private readonly TestFixture _f = new();
    public void Dispose() => _f.Dispose();
    private static readonly UserRole[] Admin = { UserRole.PlatformAdmin };
    private static readonly UserRole[] Op = { UserRole.StoreOperator };
    private static readonly UserRole[] Buyer = { UserRole.PetOwner };

    private Task<T> As<T>(Guid user, UserRole[] roles, Func<IMarketplaceService, Task<T>> action) => _f.RunAs(user, roles, action);

    private async Task<(Guid admin, Guid op, Guid store)> StoreAsync()
    {
        var admin = await _f.SeedUserAsync(UserRole.PlatformAdmin);
        var op = await _f.SeedUserAsync(UserRole.StoreOperator);
        var store = await As(admin, Admin, s => s.CreateStoreAsync(new("PetShop Manzanillo", op, "Limón")));
        store.Success.Should().BeTrue(string.Join(",", store.Errors));
        return (admin, op, store.Value!.Id);
    }

    private async Task<Guid> ProductAsync(Guid op, Guid store, string name, decimal price, int stock, bool publish = true)
    {
        var p = await As(op, Op, s => s.CreateProductAsync(new(store, name, "desc", price)));
        p.Success.Should().BeTrue(string.Join(",", p.Errors));
        if (stock != 0) (await As(op, Op, s => s.RegisterInventoryMovementAsync(new(p.Value!.Id, stock, "Compra inicial")))).Success.Should().BeTrue();
        if (publish) await As(op, Op, s => s.PublishProductAsync(new(p.Value!.Id)));
        return p.Value!.Id;
    }

    private Task<Result<OrderDto>> OrderAsync(Guid buyer, Guid store, params (Guid Product, int Qty)[] items) =>
        As(buyer, Buyer, s => s.CreateOrderAsync(new(buyer, store, items.Select(i => new OrderItemRequest(i.Product, i.Qty)).ToList(), Guid.NewGuid().ToString("N"))));

    private async Task<(int onHand, int reserved)> StockAsync(Guid productId)
    {
        using var scope = _f.NewScope();
        var p = await _f.Get<AppDbContext>(scope).Products.SingleAsync(x => x.Id == productId);
        return (p.StockOnHand, p.ReservedStock);
    }

    private async Task<int> NotificationsForAsync(Guid user)
    {
        using var scope = _f.NewScope();
        return await _f.Get<AppDbContext>(scope).Notifications.CountAsync(n => n.RecipientUserId == user && n.RelatedEntityType == "Order");
    }

    // ---------- M1 ----------

    [Fact]
    public async Task M1_only_admin_creates_stores_and_the_operator_must_be_an_active_store_operator()
    {
        var admin = await _f.SeedUserAsync(UserRole.PlatformAdmin);
        var op = await _f.SeedUserAsync(UserRole.StoreOperator);
        var owner = await _f.SeedUserAsync(UserRole.PetOwner);

        (await As(owner, Buyer, s => s.CreateStoreAsync(new("Pirata", op, "")))).ErrorType.Should().Be(ErrorType.Forbidden);
        (await As(admin, Admin, s => s.CreateStoreAsync(new("Tienda", owner, "")))).ErrorType.Should().Be(ErrorType.Validation);
        (await As(admin, Admin, s => s.CreateStoreAsync(new(new string('x', 201), op, "")))).ErrorType.Should().Be(ErrorType.Validation);

        var ok = await As(admin, Admin, s => s.CreateStoreAsync(new("  Tienda Feliz ", op, "Limón")));
        ok.Value!.Name.Should().Be("Tienda Feliz");
        ok.Value.OperatorName.Should().Be("StoreOperator");
        (await As(admin, Admin, s => s.GetStoresAsync())).Value!.Should().ContainSingle(x => x.Id == ok.Value.Id && x.OperatorEmail != null);
    }

    [Fact]
    public async Task M1_suspended_store_leaves_the_catalog_and_rejects_new_orders()
    {
        var (admin, op, store) = await StoreAsync();
        var product = await ProductAsync(op, store, "Croquetas", 5000m, 10);
        var buyer = await _f.SeedUserAsync(UserRole.PetOwner);

        (await As(op, Op, s => s.SetStoreStatusAsync(new(store, StoreStatus.Suspended)))).ErrorType.Should().Be(ErrorType.Forbidden);
        (await As(admin, Admin, s => s.SetStoreStatusAsync(new(store, StoreStatus.Suspended)))).Success.Should().BeTrue();

        (await As(buyer, Buyer, s => s.GetStoresAsync())).Value!.Should().NotContain(x => x.Id == store);
        (await As(buyer, Buyer, s => s.GetStoreAsync(store))).ErrorType.Should().Be(ErrorType.NotFound);
        (await As(buyer, Buyer, s => s.GetProductsAsync(store))).ErrorType.Should().Be(ErrorType.NotFound);
        (await OrderAsync(buyer, store, (product, 1))).ErrorType.Should().Be(ErrorType.Validation);
        (await As(op, Op, s => s.GetStoresAsync())).Value!.Should().ContainSingle(x => x.Id == store && x.Status == "Suspended");

        (await As(admin, Admin, s => s.SetStoreStatusAsync(new(store, StoreStatus.Active)))).Success.Should().BeTrue();
        (await OrderAsync(buyer, store, (product, 1))).Success.Should().BeTrue();
    }

    // ---------- M2 ----------

    [Fact]
    public async Task M2_product_needs_valid_name_and_price_and_only_its_operator_can_manage_it()
    {
        var (_, op, store) = await StoreAsync();
        var intruder = await _f.SeedUserAsync(UserRole.StoreOperator);

        var zero = await As(op, Op, s => s.CreateProductAsync(new(store, "Collar", null, 0m)));
        zero.ErrorType.Should().Be(ErrorType.Validation);
        // Bug (prueba móvil 2026-12-03): el mensaje salía en formato inglés ("₡9,999,999.00") y la pantalla usa es-CR.
        var crc = System.Globalization.CultureInfo.GetCultureInfo("es-CR");
        zero.Errors.Should().ContainSingle().Which.Should().Contain("₡" + 9_999_999m.ToString("N2", crc)).And.Contain("₡" + 0.01m.ToString("N2", crc));
        (await As(op, Op, s => s.CreateProductAsync(new(store, "Collar", null, 10_000_000m)))).ErrorType.Should().Be(ErrorType.Validation);
        (await As(op, Op, s => s.CreateProductAsync(new(store, " ", null, 10m)))).ErrorType.Should().Be(ErrorType.Validation);
        (await As(op, Op, s => s.CreateProductAsync(new(store, "Collar", new string('d', 2001), 10m)))).ErrorType.Should().Be(ErrorType.Validation);
        (await As(intruder, Op, s => s.CreateProductAsync(new(store, "Collar", null, 10m)))).ErrorType.Should().Be(ErrorType.Forbidden);

        var product = await ProductAsync(op, store, "Collar", 3500m, 0, publish: false);
        (await As(intruder, Op, s => s.UpdateProductAsync(new(product, "Hackeado", null, 1m)))).ErrorType.Should().Be(ErrorType.Forbidden);
        (await As(intruder, Op, s => s.PublishProductAsync(new(product)))).ErrorType.Should().Be(ErrorType.Forbidden);
        (await As(intruder, Op, s => s.GetProductAsync(product))).ErrorType.Should().Be(ErrorType.NotFound);

        var edited = await As(op, Op, s => s.UpdateProductAsync(new(product, "Collar reflectivo", "Talla M", 4200.50m)));
        edited.Value!.Should().Match<ProductDto>(p => p.Name == "Collar reflectivo" && p.Price == 4200.50m && !p.IsPublished);
    }

    [Fact]
    public async Task M2_buyers_only_see_published_products_without_internal_stock()
    {
        var (_, op, store) = await StoreAsync();
        var published = await ProductAsync(op, store, "Arena", 2500m, 7);
        var draft = await ProductAsync(op, store, "Juguete", 1500m, 3, publish: false);
        var buyer = await _f.SeedUserAsync(UserRole.PetOwner);

        var catalog = (await As(buyer, Buyer, s => s.GetProductsAsync(store))).Value!;
        catalog.Should().ContainSingle().Which.Should().Match<ProductDto>(p => p.Id == published && p.AvailableStock == 7 && p.StockOnHand == null);

        var own = (await As(op, Op, s => s.GetProductsAsync(store))).Value!;
        own.Select(p => p.Id).Should().BeEquivalentTo(new[] { published, draft });
        own.Should().OnlyContain(p => p.StockOnHand != null);

        await As(op, Op, s => s.UnpublishProductAsync(new(published)));
        (await As(buyer, Buyer, s => s.GetProductsAsync(store))).Value!.Should().BeEmpty();
    }

    // ---------- M3 ----------

    [Fact]
    public async Task M3_inventory_history_is_kept_and_stock_never_drops_below_reservations()
    {
        var (_, op, store) = await StoreAsync();
        var product = await ProductAsync(op, store, "Shampoo", 4000m, 10);
        var buyer = await _f.SeedUserAsync(UserRole.PetOwner);
        (await OrderAsync(buyer, store, (product, 4))).Success.Should().BeTrue();

        (await As(op, Op, s => s.RegisterInventoryMovementAsync(new(product, -7, "Merma")))).ErrorType.Should().Be(ErrorType.Conflict);
        (await As(op, Op, s => s.RegisterInventoryMovementAsync(new(product, 0, "Nada")))).ErrorType.Should().Be(ErrorType.Validation);
        (await As(op, Op, s => s.RegisterInventoryMovementAsync(new(product, 100_001, "Exceso")))).ErrorType.Should().Be(ErrorType.Validation);
        (await As(op, Op, s => s.RegisterInventoryMovementAsync(new(product, 5, " ")))).ErrorType.Should().Be(ErrorType.Validation);

        _f.Clock.Advance(TimeSpan.FromMinutes(5));
        var status = await As(op, Op, s => s.RegisterInventoryMovementAsync(new(product, -6, "Producto vencido")));
        status.Value!.Should().Be(new InventoryStatusDto(product, 4, 4, 0));
        (await StockAsync(product)).Should().Be((4, 4));

        var history = (await As(op, Op, s => s.GetInventoryMovementsAsync(product))).Value!;
        history.Select(m => (m.Quantity, m.Reason)).Should().Equal((-6, "Producto vencido"), (10, "Compra inicial"));

        var intruder = await _f.SeedUserAsync(UserRole.StoreOperator);
        (await As(intruder, Op, s => s.GetInventoryMovementsAsync(product))).ErrorType.Should().Be(ErrorType.NotFound);
        (await As(intruder, Op, s => s.RegisterInventoryMovementAsync(new(product, 1, "x")))).ErrorType.Should().Be(ErrorType.Forbidden);
    }

    // ---------- M4 ----------

    [Fact]
    public async Task M4_order_uses_database_prices_reserves_stock_and_notifies_the_store()
    {
        var (_, op, store) = await StoreAsync();
        var food = await ProductAsync(op, store, "Croquetas", 12500.50m, 5);
        var toy = await ProductAsync(op, store, "Pelota", 1500m, 5);
        var buyer = await _f.SeedUserAsync(UserRole.PetOwner);

        var order = await OrderAsync(buyer, store, (food, 2), (toy, 1), (toy, 1));
        order.Success.Should().BeTrue(string.Join(",", order.Errors));
        order.Value!.Total.Should().Be(2 * 12500.50m + 2 * 1500m);
        order.Value.Status.Should().Be("Pending");
        (await StockAsync(food)).Should().Be((5, 2));
        (await StockAsync(toy)).Should().Be((5, 2));
        (await NotificationsForAsync(op)).Should().Be(1);
    }

    [Fact]
    public async Task M4_drafts_products_of_other_stores_excess_and_non_owners_are_rejected()
    {
        var (admin, op, store) = await StoreAsync();
        var draft = await ProductAsync(op, store, "Borrador", 100m, 5, publish: false);
        var available = await ProductAsync(op, store, "Disponible", 100m, 2);
        var op2 = await _f.SeedUserAsync(UserRole.StoreOperator);
        var other = (await As(admin, Admin, s => s.CreateStoreAsync(new("Otra", op2, "")))).Value!.Id;
        var foreign = await ProductAsync(op2, other, "Ajeno", 100m, 5);
        var buyer = await _f.SeedUserAsync(UserRole.PetOwner);

        (await OrderAsync(buyer, store, (draft, 1))).ErrorType.Should().Be(ErrorType.Conflict);
        (await OrderAsync(buyer, store, (foreign, 1))).ErrorType.Should().Be(ErrorType.Conflict);
        (await OrderAsync(buyer, store, (available, 3))).ErrorType.Should().Be(ErrorType.Conflict);
        (await OrderAsync(buyer, store, (available, 0))).ErrorType.Should().Be(ErrorType.Validation);
        (await As(buyer, Buyer, s => s.CreateOrderAsync(new(buyer, store, new[] { new OrderItemRequest(available, 1) }, "k", new string('n', 501)))))
            .ErrorType.Should().Be(ErrorType.Validation);
        (await As(op, Op, s => s.CreateOrderAsync(new(op, store, new[] { new OrderItemRequest(available, 1) }, "k2")))).ErrorType.Should().Be(ErrorType.Forbidden);
        (await StockAsync(available)).Should().Be((2, 0));
    }

    // ---------- M5 ----------

    [Fact]
    public async Task M5_store_orders_are_only_visible_and_actionable_by_their_operator()
    {
        var (_, op, store) = await StoreAsync();
        var product = await ProductAsync(op, store, "Cama", 20000m, 5);
        var buyer = await _f.SeedUserAsync(UserRole.PetOwner);
        var order = (await OrderAsync(buyer, store, (product, 1))).Value!;
        var intruder = await _f.SeedUserAsync(UserRole.StoreOperator);

        var list = (await As(op, Op, s => s.GetStoreOrdersAsync(store))).Value!;
        list.Should().ContainSingle().Which.Should().Match<OrderDto>(o => o.BuyerName == "PetOwner" && o.BuyerEmail!.EndsWith("@test.com") && o.StoreName == "PetShop Manzanillo");
        (await As(intruder, Op, s => s.GetStoreOrdersAsync(store))).ErrorType.Should().Be(ErrorType.Forbidden);
        (await As(intruder, Op, s => s.GetOrderAsync(order.Id))).ErrorType.Should().Be(ErrorType.Forbidden);
        (await As(intruder, Op, s => s.AcceptOrderAsync(new(order.Id)))).ErrorType.Should().Be(ErrorType.Forbidden);
    }

    [Fact]
    public async Task M5_operator_follows_the_order_lifecycle_and_rejection_requires_a_reason()
    {
        var (_, op, store) = await StoreAsync();
        var product = await ProductAsync(op, store, "Pechera", 8000m, 10);
        var buyer = await _f.SeedUserAsync(UserRole.PetOwner);
        var first = (await OrderAsync(buyer, store, (product, 3))).Value!;
        var second = (await OrderAsync(buyer, store, (product, 2))).Value!;

        (await As(op, Op, s => s.RejectOrderAsync(new(first.Id, " ")))).ErrorType.Should().Be(ErrorType.Validation);
        (await As(op, Op, s => s.UpdateOrderStatusAsync(new(first.Id, OrderStatus.Rejected)))).ErrorType.Should().Be(ErrorType.Validation);
        (await As(op, Op, s => s.UpdateOrderStatusAsync(new(first.Id, OrderStatus.Delivered)))).ErrorType.Should().Be(ErrorType.Conflict);
        var rejected = await As(op, Op, s => s.RejectOrderAsync(new(first.Id, "Sin reparto a esa zona")));
        rejected.Value!.Notes.Should().Contain("Sin reparto a esa zona");
        (await StockAsync(product)).Should().Be((10, 2));

        (await As(op, Op, s => s.AcceptOrderAsync(new(second.Id)))).Value!.Status.Should().Be("Accepted");
        (await As(op, Op, s => s.UpdateOrderStatusAsync(new(second.Id, OrderStatus.InPreparation)))).Value!.Status.Should().Be("InPreparation");
        (await As(op, Op, s => s.UpdateOrderStatusAsync(new(second.Id, OrderStatus.Delivered)))).Value!.Status.Should().Be("Delivered");
        (await StockAsync(product)).Should().Be((8, 0));
        (await As(op, Op, s => s.UpdateOrderStatusAsync(new(second.Id, OrderStatus.Cancelled)))).ErrorType.Should().Be(ErrorType.Conflict);
        (await NotificationsForAsync(buyer)).Should().Be(4); // rechazo, aceptado, en preparación, entregado
    }

    // ---------- M6 ----------

    [Fact]
    public async Task M6_buyer_sees_only_own_orders_and_cancels_only_while_pending()
    {
        var (_, op, store) = await StoreAsync();
        var product = await ProductAsync(op, store, "Snack", 1000m, 10);
        var buyer = await _f.SeedUserAsync(UserRole.PetOwner);
        var stranger = await _f.SeedUserAsync(UserRole.PetOwner);
        var pending = (await OrderAsync(buyer, store, (product, 3))).Value!;
        _f.Clock.Advance(TimeSpan.FromMinutes(1));
        var accepted = (await OrderAsync(buyer, store, (product, 2))).Value!;
        await OrderAsync(stranger, store, (product, 1));
        await As(op, Op, s => s.AcceptOrderAsync(new(accepted.Id)));

        var mine = (await As(buyer, Buyer, s => s.GetMyOrdersAsync())).Value!;
        mine.Select(o => o.Id).Should().Equal(accepted.Id, pending.Id); // más reciente primero
        mine.Should().OnlyContain(o => o.StoreName == "PetShop Manzanillo");

        (await As(stranger, Buyer, s => s.GetOrderAsync(pending.Id))).ErrorType.Should().Be(ErrorType.Forbidden);
        (await As(stranger, Buyer, s => s.CancelMyOrderAsync(new(pending.Id)))).ErrorType.Should().Be(ErrorType.NotFound);
        (await As(buyer, Buyer, s => s.CancelMyOrderAsync(new(accepted.Id)))).ErrorType.Should().Be(ErrorType.Conflict);

        var notificationsBefore = await NotificationsForAsync(op);
        (await As(buyer, Buyer, s => s.CancelMyOrderAsync(new(pending.Id)))).Value!.Status.Should().Be("Cancelled");
        (await StockAsync(product)).Should().Be((10, 3)); // quedan reservadas 2 (aceptado) + 1 (del otro comprador)
        (await NotificationsForAsync(op)).Should().Be(notificationsBefore + 1);
    }
}
