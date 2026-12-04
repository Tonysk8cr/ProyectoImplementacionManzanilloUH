using FluentValidation;
using Microsoft.EntityFrameworkCore;
using VetPlatform.Application.Common;
using VetPlatform.Application.Features.Audit;
using VetPlatform.Application.Features.Marketplace;
using VetPlatform.Domain.Entities.Audit;
using VetPlatform.Domain.Entities.Marketplace;
using VetPlatform.Domain.Entities.Organizations;
using VetPlatform.Domain.Enums;
using VetPlatform.Domain.Exceptions;
using VetPlatform.Domain.Interfaces.Repositories;

namespace VetPlatform.Infrastructure.Services;

/// <summary>Feature #16 Marketplace (PBIs M1–M6). Toda la autorización por recurso vive aquí:
/// el operador solo toca su tienda y el comprador solo sus pedidos, sin importar qué id llegue en la URL.</summary>
public class MarketplaceService : IMarketplaceService
{
    private const int MaxConcurrencyRetries = 3;
    private readonly IStoreRepository _stores;
    private readonly IProductRepository _products;
    private readonly IInventoryMovementRepository _movements;
    private readonly IOrderRepository _orders;
    private readonly IUserRepository _users;
    private readonly INotificationService _notifications;
    private readonly IAuditService _audit;
    private readonly ICurrentUserService _user;
    private readonly IUnitOfWork _uow;
    private readonly TimeProvider _time;
    private readonly IValidator<CreateOrderCommand> _orderValidator;

    public MarketplaceService(IStoreRepository stores, IProductRepository products, IInventoryMovementRepository movements, IOrderRepository orders,
        IUserRepository users, INotificationService notifications, IAuditService audit, ICurrentUserService user, IUnitOfWork uow, TimeProvider time,
        IValidator<CreateOrderCommand> orderValidator)
    {
        _stores = stores; _products = products; _movements = movements; _orders = orders; _users = users; _notifications = notifications;
        _audit = audit; _user = user; _uow = uow; _time = time; _orderValidator = orderValidator;
    }

    private Guid Actor => _user.UserId ?? Guid.Empty;
    private bool IsAdmin => _user.IsInRole(UserRole.PlatformAdmin);

    private async Task<Store?> GetOperatedStoreAsync(Guid storeId, CancellationToken ct)
    {
        var store = await _stores.GetByIdAsync(storeId, ct);
        return store != null && store.OperatorUserId == Actor && _user.IsInRole(UserRole.StoreOperator) ? store : null;
    }

    private static ProductDto OperatorView(Product p) => p.ToDto() with { StockOnHand = p.StockOnHand, ReservedStock = p.ReservedStock };

    // ---------- M1: tiendas ----------

    public async Task<Result<StoreDto>> CreateStoreAsync(CreateStoreCommand cmd, CancellationToken ct = default)
    {
        if (!IsAdmin) return Result<StoreDto>.Forbidden();
        if (string.IsNullOrWhiteSpace(cmd.Name) || cmd.Name.Trim().Length > MarketplaceLimits.MaxName)
            return Result<StoreDto>.Invalid($"El nombre es obligatorio (máximo {MarketplaceLimits.MaxName} caracteres).");
        if ((cmd.Address ?? "").Trim().Length > MarketplaceLimits.MaxAddress)
            return Result<StoreDto>.Invalid($"La dirección admite máximo {MarketplaceLimits.MaxAddress} caracteres.");
        var op = await _users.GetWithRolesAsync(cmd.OperatorUserId, ct);
        if (op == null || op.IsSuspended || !op.HasRole(UserRole.StoreOperator))
            return Result<StoreDto>.Invalid("El responsable debe ser una cuenta activa con rol de operador de tienda.");
        var store = new Store { Name = cmd.Name.Trim(), OperatorUserId = op.Id, Address = (cmd.Address ?? "").Trim(), CreatedAt = _time.GetUtcNow() };
        await _stores.AddAsync(store, ct);
        await _uow.SaveChangesAsync(ct);
        await _audit.LogAsync(Actor, AuditAction.Create, "Store", store.Id.ToString(), store.Id, AuditLog.Results.Allowed, null, ct);
        return Result<StoreDto>.Ok(store.ToDto() with { OperatorName = op.FullName, OperatorEmail = op.Email });
    }

    public async Task<Result<StoreDto>> SetStoreStatusAsync(SetStoreStatusCommand cmd, CancellationToken ct = default)
    {
        if (!IsAdmin) return Result<StoreDto>.Forbidden();
        if (!Enum.IsDefined(cmd.Status)) return Result<StoreDto>.Invalid("Estado de tienda inválido.");
        var store = await _stores.GetByIdAsync(cmd.StoreId, ct);
        if (store == null) return Result<StoreDto>.NotFound("Tienda no encontrada.");
        store.Status = cmd.Status;
        await _uow.SaveChangesAsync(ct);
        await _audit.LogAsync(Actor, cmd.Status == StoreStatus.Suspended ? AuditAction.Suspend : AuditAction.Update, "Store", store.Id.ToString(), store.Id,
            AuditLog.Results.Allowed, $"status={cmd.Status}", ct);
        return Result<StoreDto>.Ok(store.ToDto());
    }

    public async Task<Result<IReadOnlyList<StoreDto>>> GetStoresAsync(CancellationToken ct = default)
    {
        var stores = IsAdmin ? await _stores.GetAllAsync(activeOnly: false, ct)
            : _user.IsInRole(UserRole.StoreOperator) ? await _stores.GetByOperatorAsync(Actor, ct)
            : await _stores.GetAllAsync(activeOnly: true, ct);
        if (!IsAdmin) return Result<IReadOnlyList<StoreDto>>.Ok(stores.Select(s => s.ToDto()).ToList());
        var ops = (await _users.GetByIdsAsync(stores.Select(s => s.OperatorUserId), ct)).ToDictionary(u => u.Id);
        return Result<IReadOnlyList<StoreDto>>.Ok(stores.Select(s => s.ToDto() with
        {
            OperatorName = ops.GetValueOrDefault(s.OperatorUserId)?.FullName, OperatorEmail = ops.GetValueOrDefault(s.OperatorUserId)?.Email,
        }).ToList());
    }

    public async Task<Result<StoreDto>> GetStoreAsync(Guid storeId, CancellationToken ct = default)
    {
        var store = await _stores.GetByIdAsync(storeId, ct);
        var visible = store != null && (IsAdmin || store.Status == StoreStatus.Active || (store.OperatorUserId == Actor && _user.IsInRole(UserRole.StoreOperator)));
        return visible ? Result<StoreDto>.Ok(store!.ToDto()) : Result<StoreDto>.NotFound("Tienda no encontrada.");
    }

    // ---------- M2: productos ----------

    private static string? ValidateProduct(string? name, string? description, decimal price)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > MarketplaceLimits.MaxName)
            return $"El nombre es obligatorio (máximo {MarketplaceLimits.MaxName} caracteres).";
        if ((description ?? "").Length > MarketplaceLimits.MaxDescription)
            return $"La descripción admite máximo {MarketplaceLimits.MaxDescription} caracteres.";
        if (price < (decimal)MarketplaceLimits.MinPrice || price > (decimal)MarketplaceLimits.MaxPrice)
            return string.Create(System.Globalization.CultureInfo.GetCultureInfo("es-CR"), // mismo formato que los montos en pantalla
                $"El precio debe estar entre ₡{MarketplaceLimits.MinPrice:N2} y ₡{MarketplaceLimits.MaxPrice:N2}.");
        return null;
    }

    public async Task<Result<ProductDto>> CreateProductAsync(CreateProductCommand cmd, CancellationToken ct = default)
    {
        var store = await GetOperatedStoreAsync(cmd.StoreId, ct);
        if (store == null) return Result<ProductDto>.Forbidden("No opera esta tienda.");
        if (ValidateProduct(cmd.Name, cmd.Description, cmd.Price) is { } error) return Result<ProductDto>.Invalid(error);
        var now = _time.GetUtcNow();
        var p = new Product { StoreId = store.Id, Name = cmd.Name.Trim(), Description = cmd.Description?.Trim(), Price = cmd.Price, CreatedAt = now, UpdatedAt = now };
        await _products.AddAsync(p, ct);
        await _uow.SaveChangesAsync(ct);
        await _audit.LogAsync(Actor, AuditAction.Create, "Product", p.Id.ToString(), store.Id, AuditLog.Results.Allowed, null, ct);
        return Result<ProductDto>.Ok(OperatorView(p));
    }

    private async Task<Result<ProductDto>> MutateProductAsync(Guid productId, Action<Product> mutate, string detail, CancellationToken ct)
    {
        var p = await _products.GetByIdAsync(productId, ct);
        if (p == null) return Result<ProductDto>.NotFound("Producto no encontrado.");
        if (await GetOperatedStoreAsync(p.StoreId, ct) == null) return Result<ProductDto>.Forbidden("No opera esta tienda.");
        mutate(p);
        p.UpdatedAt = _time.GetUtcNow();
        await _uow.SaveChangesAsync(ct);
        await _audit.LogAsync(Actor, AuditAction.Update, "Product", p.Id.ToString(), p.StoreId, AuditLog.Results.Allowed, detail, ct);
        return Result<ProductDto>.Ok(OperatorView(p));
    }

    public Task<Result<ProductDto>> UpdateProductAsync(UpdateProductCommand cmd, CancellationToken ct = default)
    {
        if (ValidateProduct(cmd.Name, cmd.Description, cmd.Price) is { } error) return Task.FromResult(Result<ProductDto>.Invalid(error));
        return MutateProductAsync(cmd.ProductId, p => { p.Name = cmd.Name.Trim(); p.Description = cmd.Description?.Trim(); p.Price = cmd.Price; }, "edit", ct);
    }

    public Task<Result<ProductDto>> PublishProductAsync(PublishProductCommand cmd, CancellationToken ct = default) =>
        MutateProductAsync(cmd.ProductId, p => p.IsPublished = true, "published", ct);

    public Task<Result<ProductDto>> UnpublishProductAsync(UnpublishProductCommand cmd, CancellationToken ct = default) =>
        MutateProductAsync(cmd.ProductId, p => p.IsPublished = false, "unpublished", ct);

    public async Task<Result<ProductDto>> GetProductAsync(Guid productId, CancellationToken ct = default)
    {
        var p = await _products.GetByIdAsync(productId, ct);
        if (p == null || await GetOperatedStoreAsync(p.StoreId, ct) == null) return Result<ProductDto>.NotFound("Producto no encontrado.");
        return Result<ProductDto>.Ok(OperatorView(p));
    }

    public async Task<Result<IReadOnlyList<ProductDto>>> GetProductsAsync(Guid storeId, CancellationToken ct = default)
    {
        var store = await _stores.GetByIdAsync(storeId, ct);
        if (store == null) return Result<IReadOnlyList<ProductDto>>.NotFound("Tienda no encontrada.");
        var isOperator = store.OperatorUserId == Actor && _user.IsInRole(UserRole.StoreOperator);
        if (!isOperator && store.Status != StoreStatus.Active) return Result<IReadOnlyList<ProductDto>>.NotFound("La tienda no está disponible.");
        var list = await _products.GetByStoreAsync(storeId, publishedOnly: !isOperator, ct);
        return Result<IReadOnlyList<ProductDto>>.Ok(list.Select(p => isOperator ? OperatorView(p) : p.ToDto()).ToList());
    }

    // ---------- M3: inventario ----------

    public async Task<Result<InventoryStatusDto>> RegisterInventoryMovementAsync(RegisterInventoryMovementCommand cmd, CancellationToken ct = default)
    {
        if (cmd.Quantity == 0 || Math.Abs((long)cmd.Quantity) > MarketplaceLimits.MaxMovement)
            return Result<InventoryStatusDto>.Invalid($"La cantidad debe ser distinta de cero y no superar {MarketplaceLimits.MaxMovement:N0} unidades.");
        if (string.IsNullOrWhiteSpace(cmd.Reason) || cmd.Reason.Trim().Length > MarketplaceLimits.MaxReason)
            return Result<InventoryStatusDto>.Invalid($"El motivo es obligatorio (máximo {MarketplaceLimits.MaxReason} caracteres).");
        var p = await _products.GetByIdAsync(cmd.ProductId, ct);
        if (p == null) return Result<InventoryStatusDto>.NotFound("Producto no encontrado.");
        if (await GetOperatedStoreAsync(p.StoreId, ct) == null) return Result<InventoryStatusDto>.Forbidden("No opera esta tienda.");
        try
        {
            await _uow.ExecuteInTransactionAsync(async () =>
            {
                p.ApplyMovement(cmd.Quantity);
                await _movements.AddAsync(new InventoryMovement { ProductId = p.Id, Quantity = cmd.Quantity, Reason = cmd.Reason.Trim(), UserId = Actor, CreatedAt = _time.GetUtcNow() }, ct);
                await _uow.SaveChangesAsync(ct);
                return true;
            }, ct);
        }
        catch (BusinessRuleViolationException ex) { await DiscardPendingAsync(new[] { p.Id }, ct); return Result<InventoryStatusDto>.Conflict(ex.Message); }
        catch (DbUpdateConcurrencyException) { await DiscardPendingAsync(new[] { p.Id }, ct); return Result<InventoryStatusDto>.Conflict("El inventario cambió; reintente."); }
        await _audit.LogAsync(Actor, AuditAction.Update, "Product", p.Id.ToString(), p.StoreId, AuditLog.Results.Allowed, $"stock{cmd.Quantity:+#;-#}", ct);
        return Result<InventoryStatusDto>.Ok(new InventoryStatusDto(p.Id, p.StockOnHand, p.ReservedStock, p.AvailableStock));
    }

    public async Task<Result<IReadOnlyList<InventoryMovementDto>>> GetInventoryMovementsAsync(Guid productId, CancellationToken ct = default)
    {
        var p = await _products.GetByIdAsync(productId, ct);
        if (p == null || await GetOperatedStoreAsync(p.StoreId, ct) == null) return Result<IReadOnlyList<InventoryMovementDto>>.NotFound("Producto no encontrado.");
        var list = await _movements.GetByProductAsync(productId, ct);
        return Result<IReadOnlyList<InventoryMovementDto>>.Ok(list.Select(m => new InventoryMovementDto(m.CreatedAt, m.Quantity, m.Reason)).ToList());
    }

    // ---------- M4: pedidos del propietario ----------

    public async Task<Result<OrderDto>> CreateOrderAsync(CreateOrderCommand cmd, CancellationToken ct = default)
    {
        if (cmd.BuyerUserId != Actor || !_user.IsInRole(UserRole.PetOwner)) return Result<OrderDto>.Forbidden();
        var v = await _orderValidator.ValidateAsync(cmd, ct);
        if (!v.IsValid) return Result<OrderDto>.Invalid(v.Errors.Select(e => e.ErrorMessage).ToArray());

        // Idempotency: same buyer + key returns the original order without reserving again.
        var existing = await _orders.GetByIdempotencyKeyAsync(Actor, cmd.IdempotencyKey, ct);
        if (existing != null) return Result<OrderDto>.Ok(existing.ToDto());

        var store = await _stores.GetByIdAsync(cmd.StoreId, ct);
        if (store == null || store.Status != StoreStatus.Active) return Result<OrderDto>.Invalid("La tienda no está disponible.");
        var lines = cmd.Items.GroupBy(i => i.ProductId).Select(g => (ProductId: g.Key, Quantity: g.Sum(x => x.Quantity))).ToList();

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var order = await _uow.ExecuteInTransactionAsync(async () =>
                {
                    var products = (await _products.GetByIdsAsync(lines.Select(l => l.ProductId), ct)).ToDictionary(p => p.Id);
                    var now = _time.GetUtcNow();
                    var o = new Order { BuyerUserId = Actor, StoreId = store.Id, Status = OrderStatus.Pending, CreatedAt = now, UpdatedAt = now,
                        Notes = string.IsNullOrWhiteSpace(cmd.Notes) ? null : cmd.Notes.Trim(), IdempotencyKey = cmd.IdempotencyKey };
                    foreach (var (productId, qty) in lines)
                    {
                        // Price and name always come from the database, never from the client.
                        if (!products.TryGetValue(productId, out var p) || p.StoreId != store.Id || !p.IsPublished)
                            throw new BusinessRuleViolationException("Uno de los productos ya no está disponible en esta tienda.");
                        p.Reserve(qty); // all-or-nothing: any failure rolls back the whole transaction
                        o.Items.Add(new OrderItem { OrderId = o.Id, ProductId = p.Id, ProductName = p.Name, UnitPrice = p.Price, Quantity = qty, ReservedQuantity = qty });
                    }
                    await _orders.AddAsync(o, ct);
                    await _notifications.EnqueueAsync(store.OperatorUserId, "Nuevo pedido", $"Pedido {o.Id} pendiente de aceptación.", o.Id, "Order", ct);
                    await _uow.SaveChangesAsync(ct); // Version tokens detect concurrent reservations
                    return o;
                }, ct);
                await _audit.LogAsync(Actor, AuditAction.Create, "Order", order.Id.ToString(), store.Id, AuditLog.Results.Allowed, null, ct);
                return Result<OrderDto>.Ok(order.ToDto());
            }
            catch (BusinessRuleViolationException ex)
            {
                await DiscardPendingAsync(lines.Select(l => l.ProductId), ct);
                return Result<OrderDto>.Conflict(ex.Message);
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaxConcurrencyRetries)
            {
                await DiscardPendingAsync(lines.Select(l => l.ProductId), ct); // reload fresh stock and retry
            }
            catch (DbUpdateConcurrencyException)
            {
                await DiscardPendingAsync(lines.Select(l => l.ProductId), ct);
                return Result<OrderDto>.Conflict("Alta concurrencia sobre el stock; reintente.");
            }
            catch (DbUpdateException)
            {
                // Unique (buyer, idempotency key) violated by a concurrent identical request.
                _uow.DiscardUnsavedChanges();
                var dup = await _orders.GetByIdempotencyKeyAsync(Actor, cmd.IdempotencyKey, ct);
                if (dup != null) return Result<OrderDto>.Ok(dup.ToDto());
                throw;
            }
        }
    }

    private async Task DiscardPendingAsync(IEnumerable<Guid> productIds, CancellationToken ct)
    {
        foreach (var p in await _products.GetByIdsAsync(productIds, ct)) await _products.ReloadAsync(p, ct);
        _uow.DiscardUnsavedChanges();
    }

    /// <summary>Añade nombre de tienda y de comprador para las pantallas.</summary>
    private async Task<IReadOnlyList<OrderDto>> WithNamesAsync(IReadOnlyList<Order> orders, CancellationToken ct)
    {
        var stores = new Dictionary<Guid, string>();
        foreach (var id in orders.Select(o => o.StoreId).Distinct())
            if (await _stores.GetByIdAsync(id, ct) is { } s) stores[id] = s.Name;
        var buyers = (await _users.GetByIdsAsync(orders.Select(o => o.BuyerUserId), ct)).ToDictionary(u => u.Id);
        return orders.Select(o => o.ToDto() with
        {
            StoreName = stores.GetValueOrDefault(o.StoreId),
            BuyerName = buyers.GetValueOrDefault(o.BuyerUserId)?.FullName,
            BuyerEmail = buyers.GetValueOrDefault(o.BuyerUserId)?.Email,
        }).ToList();
    }

    public async Task<Result<IReadOnlyList<OrderDto>>> GetMyOrdersAsync(CancellationToken ct = default)
    {
        if (_user.UserId == null) return Result<IReadOnlyList<OrderDto>>.Forbidden();
        return Result<IReadOnlyList<OrderDto>>.Ok(await WithNamesAsync(await _orders.GetByBuyerAsync(Actor, ct), ct));
    }

    public async Task<Result<OrderDto>> CancelMyOrderAsync(CancelOrderCommand cmd, CancellationToken ct = default)
    {
        var o = await _orders.GetWithItemsAsync(cmd.OrderId, ct);
        if (o == null || o.BuyerUserId != Actor || _user.UserId == null) return Result<OrderDto>.NotFound("Pedido no encontrado.");
        if (o.Status != OrderStatus.Pending) return Result<OrderDto>.Conflict("Solo puedes cancelar un pedido que sigue pendiente.");
        var store = await _stores.GetByIdAsync(o.StoreId, ct);
        return await ApplyTransitionAsync(o, OrderStatus.Cancelled, null, store?.OperatorUserId ?? Guid.Empty, ct);
    }

    // ---------- M5: pedidos de la tienda ----------

    public async Task<Result<OrderDto>> GetOrderAsync(Guid id, CancellationToken ct = default)
    {
        var o = await _orders.GetWithItemsAsync(id, ct);
        if (o == null) return Result<OrderDto>.NotFound("Pedido no encontrado.");
        if (o.BuyerUserId != Actor && await GetOperatedStoreAsync(o.StoreId, ct) == null) return Result<OrderDto>.Forbidden();
        return Result<OrderDto>.Ok((await WithNamesAsync(new[] { o }, ct))[0]);
    }

    public async Task<Result<IReadOnlyList<OrderDto>>> GetStoreOrdersAsync(Guid storeId, CancellationToken ct = default)
    {
        if (await GetOperatedStoreAsync(storeId, ct) == null) return Result<IReadOnlyList<OrderDto>>.Forbidden("No opera esta tienda.");
        return Result<IReadOnlyList<OrderDto>>.Ok(await WithNamesAsync(await _orders.GetByStoreAsync(storeId, ct), ct));
    }

    public Task<Result<OrderDto>> AcceptOrderAsync(AcceptOrderCommand cmd, CancellationToken ct = default) =>
        OperatorTransitionAsync(cmd.OrderId, OrderStatus.Accepted, null, ct);

    public Task<Result<OrderDto>> RejectOrderAsync(RejectOrderCommand cmd, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(cmd.Reason) || cmd.Reason.Trim().Length > MarketplaceLimits.MaxReason)
            return Task.FromResult(Result<OrderDto>.Invalid($"Indica el motivo del rechazo (máximo {MarketplaceLimits.MaxReason} caracteres)."));
        return OperatorTransitionAsync(cmd.OrderId, OrderStatus.Rejected, cmd.Reason.Trim(), ct);
    }

    public Task<Result<OrderDto>> UpdateOrderStatusAsync(UpdateOrderStatusCommand cmd, CancellationToken ct = default)
    {
        // Rejection always goes through RejectOrderAsync so it carries a reason.
        if (cmd.NewStatus is not (OrderStatus.Accepted or OrderStatus.InPreparation or OrderStatus.Delivered or OrderStatus.Cancelled))
            return Task.FromResult(Result<OrderDto>.Invalid("Estado de pedido inválido."));
        return OperatorTransitionAsync(cmd.OrderId, cmd.NewStatus, null, ct);
    }

    private async Task<Result<OrderDto>> OperatorTransitionAsync(Guid orderId, OrderStatus next, string? reason, CancellationToken ct)
    {
        var o = await _orders.GetWithItemsAsync(orderId, ct);
        if (o == null) return Result<OrderDto>.NotFound("Pedido no encontrado.");
        if (await GetOperatedStoreAsync(o.StoreId, ct) == null) return Result<OrderDto>.Forbidden("No opera esta tienda.");
        return await ApplyTransitionAsync(o, next, reason, o.BuyerUserId, ct);
    }

    private async Task<Result<OrderDto>> ApplyTransitionAsync(Order o, OrderStatus next, string? reason, Guid notifyUserId, CancellationToken ct)
    {
        if (!o.CanTransitionTo(next))
            return Result<OrderDto>.Conflict($"El pedido está {OrderStatusText.Label(o.Status.ToString()).ToLowerInvariant()} y no puede pasar a {OrderStatusText.Label(next.ToString()).ToLowerInvariant()}.");
        try
        {
            await _uow.ExecuteInTransactionAsync(async () =>
            {
                var products = (await _products.GetByIdsAsync(o.Items.Select(i => i.ProductId), ct)).ToDictionary(p => p.Id);
                var now = _time.GetUtcNow();
                foreach (var item in o.Items.Where(i => products.ContainsKey(i.ProductId)))
                {
                    var p = products[item.ProductId];
                    if (next is OrderStatus.Rejected or OrderStatus.Cancelled) p.ReleaseReservation(item.ReservedQuantity);
                    else if (next == OrderStatus.Delivered)
                    {
                        p.ConsumeReservation(item.ReservedQuantity);
                        await _movements.AddAsync(new InventoryMovement { ProductId = p.Id, Quantity = -item.ReservedQuantity, Reason = $"Pedido {o.Id} entregado", UserId = Actor, CreatedAt = now }, ct);
                    }
                    if (next is OrderStatus.Rejected or OrderStatus.Cancelled or OrderStatus.Delivered) item.ReservedQuantity = 0;
                }
                o.TransitionTo(next, now);
                if (reason != null) o.Notes = string.IsNullOrEmpty(o.Notes) ? $"Motivo: {reason}" : $"{o.Notes}\nMotivo: {reason}";
                if (notifyUserId != Guid.Empty)
                    await _notifications.EnqueueAsync(notifyUserId, "Actualización de pedido", $"El pedido {o.Id} está ahora {OrderStatusText.Label(next.ToString()).ToLowerInvariant()}.", o.Id, "Order", ct);
                await _uow.SaveChangesAsync(ct);
                return true;
            }, ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            await DiscardPendingAsync(o.Items.Select(i => i.ProductId), ct);
            return Result<OrderDto>.Conflict("El pedido o el stock cambió; recarga e inténtalo de nuevo.");
        }
        await _audit.LogAsync(Actor, AuditAction.Update, "Order", o.Id.ToString(), o.StoreId, AuditLog.Results.Allowed, $"status={next}", ct);
        return Result<OrderDto>.Ok(o.ToDto());
    }
}
