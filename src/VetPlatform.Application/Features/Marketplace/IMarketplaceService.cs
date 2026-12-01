using VetPlatform.Application.Common;
namespace VetPlatform.Application.Features.Marketplace;

public interface IMarketplaceService
{
    // M1 — tiendas (PlatformAdmin)
    Task<Result<StoreDto>> CreateStoreAsync(CreateStoreCommand cmd, CancellationToken ct = default);
    Task<Result<StoreDto>> SetStoreStatusAsync(SetStoreStatusCommand cmd, CancellationToken ct = default);
    /// <summary>PlatformAdmin: todas; StoreOperator: las que opera; resto: solo tiendas activas.</summary>
    Task<Result<IReadOnlyList<StoreDto>>> GetStoresAsync(CancellationToken ct = default);
    Task<Result<StoreDto>> GetStoreAsync(Guid storeId, CancellationToken ct = default);

    // M2/M3 — productos e inventario (StoreOperator)
    Task<Result<ProductDto>> CreateProductAsync(CreateProductCommand cmd, CancellationToken ct = default);
    Task<Result<ProductDto>> UpdateProductAsync(UpdateProductCommand cmd, CancellationToken ct = default);
    Task<Result<ProductDto>> PublishProductAsync(PublishProductCommand cmd, CancellationToken ct = default);
    Task<Result<ProductDto>> UnpublishProductAsync(UnpublishProductCommand cmd, CancellationToken ct = default);
    Task<Result<ProductDto>> GetProductAsync(Guid productId, CancellationToken ct = default);
    Task<Result<IReadOnlyList<ProductDto>>> GetProductsAsync(Guid storeId, CancellationToken ct = default);
    Task<Result<InventoryStatusDto>> RegisterInventoryMovementAsync(RegisterInventoryMovementCommand cmd, CancellationToken ct = default);
    Task<Result<IReadOnlyList<InventoryMovementDto>>> GetInventoryMovementsAsync(Guid productId, CancellationToken ct = default);

    // M4/M6 — pedidos del propietario
    Task<Result<OrderDto>> CreateOrderAsync(CreateOrderCommand cmd, CancellationToken ct = default);
    Task<Result<IReadOnlyList<OrderDto>>> GetMyOrdersAsync(CancellationToken ct = default);
    Task<Result<OrderDto>> CancelMyOrderAsync(CancelOrderCommand cmd, CancellationToken ct = default);

    // M5 — pedidos de la tienda (StoreOperator)
    Task<Result<OrderDto>> GetOrderAsync(Guid id, CancellationToken ct = default);
    Task<Result<IReadOnlyList<OrderDto>>> GetStoreOrdersAsync(Guid storeId, CancellationToken ct = default);
    Task<Result<OrderDto>> AcceptOrderAsync(AcceptOrderCommand cmd, CancellationToken ct = default);
    Task<Result<OrderDto>> RejectOrderAsync(RejectOrderCommand cmd, CancellationToken ct = default);
    Task<Result<OrderDto>> UpdateOrderStatusAsync(UpdateOrderStatusCommand cmd, CancellationToken ct = default);
}
