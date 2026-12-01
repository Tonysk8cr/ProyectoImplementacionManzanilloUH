namespace VetPlatform.Application.Features.Marketplace;

/// <summary>Límites compartidos por el servicio y los formularios MVC (Feature #16).
/// Evitan que un valor fuera de rango llegue a la base y termine en un error 500.</summary>
public static class MarketplaceLimits
{
    public const int MaxName = 200;          // columna Products.Name / Stores.Name
    public const int MaxDescription = 2000;
    public const int MaxAddress = 300;
    public const int MaxReason = 500;        // motivo de inventario, rechazo y notas del pedido
    public const int MaxMovement = 100_000;  // evita desbordar el stock (int)
    public const double MinPrice = 0.01;
    public const double MaxPrice = 9_999_999; // cabe en decimal(12,2)
}
