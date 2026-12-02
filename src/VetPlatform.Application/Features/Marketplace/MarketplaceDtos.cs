namespace VetPlatform.Application.Features.Marketplace;

public record StoreDto(Guid Id, string Name, string Status, Guid OperatorUserId, string Address, string? OperatorName = null, string? OperatorEmail = null);
/// <summary>StockOnHand y ReservedStock solo se llenan para el operador de la tienda.</summary>
public record ProductDto(Guid Id, Guid StoreId, string Name, string? Description, decimal Price, bool IsPublished, int AvailableStock,
    int? StockOnHand = null, int? ReservedStock = null);
public record OrderItemDto(Guid ProductId, string ProductName, decimal UnitPrice, int Quantity, int ReservedQuantity);
public record OrderDto(Guid Id, Guid BuyerUserId, Guid StoreId, string Status, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, string? Notes, decimal Total,
    IReadOnlyList<OrderItemDto> Items, string? StoreName = null, string? BuyerName = null, string? BuyerEmail = null);
public record InventoryStatusDto(Guid ProductId, int StockOnHand, int ReservedStock, int AvailableStock);
public record InventoryMovementDto(DateTimeOffset CreatedAt, int Quantity, string Reason);
