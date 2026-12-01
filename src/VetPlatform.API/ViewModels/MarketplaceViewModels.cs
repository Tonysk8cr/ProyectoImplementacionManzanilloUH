using System.ComponentModel.DataAnnotations;
using System.Globalization;
using VetPlatform.Application.Features.Marketplace;

namespace VetPlatform.API.ViewModels;

/// <summary>Formato de montos en colones, igual en todas las pantallas del marketplace.</summary>
public static class Money
{
    public static string Crc(decimal amount) => "₡" + amount.ToString("N2", CultureInfo.GetCultureInfo("es-CR"));
}

// M1 — el administrador crea la tienda y la cuenta de su operador en un solo paso.
public class CreateStoreViewModel
{
    [Required(ErrorMessage = "El nombre de la tienda es obligatorio."), StringLength(MarketplaceLimits.MaxName)]
    public string StoreName { get; set; } = "";

    [StringLength(MarketplaceLimits.MaxAddress)]
    public string? Address { get; set; }

    [Required(ErrorMessage = "El nombre del operador es obligatorio."), StringLength(200)]
    public string OperatorFullName { get; set; } = "";

    [Required(ErrorMessage = "El correo del operador es obligatorio."), EmailAddress(ErrorMessage = "Correo inválido."), StringLength(256)]
    public string OperatorEmail { get; set; } = "";

    [Required(ErrorMessage = "La contraseña inicial es obligatoria."), DataType(DataType.Password), MinLength(8, ErrorMessage = "Mínimo 8 caracteres.")]
    public string OperatorPassword { get; set; } = "";
}

// M2
public class ProductFormViewModel
{
    public Guid StoreId { get; set; }
    public Guid? ProductId { get; set; }
    public string? StoreName { get; set; }

    [Required(ErrorMessage = "El nombre es obligatorio."), StringLength(MarketplaceLimits.MaxName)]
    public string Name { get; set; } = "";

    [StringLength(MarketplaceLimits.MaxDescription)]
    public string? Description { get; set; }

    /// <summary>Texto y no decimal: así "12.50" y "12,50" se leen igual sin depender de la cultura del servidor.</summary>
    [Required(ErrorMessage = "El precio es obligatorio.")]
    [RegularExpression(@"^\d{1,7}([.,]\d{1,2})?$", ErrorMessage = "Precio inválido: usa hasta 7 dígitos y 2 decimales (ej. 12500.50).")]
    public string? Price { get; set; }

    // Method, not property: MVC validation reads every property and would parse an invalid price.
    public decimal ParsedPrice() => decimal.Parse(Price!.Replace(',', '.'), CultureInfo.InvariantCulture);
}

public class StoreProductsViewModel
{
    public required StoreDto Store { get; init; }
    public required IReadOnlyList<ProductDto> Products { get; init; }
}

// M3
public class InventoryViewModel
{
    public ProductDto? Product { get; set; }
    public IReadOnlyList<InventoryMovementDto> Movements { get; set; } = [];

    [Required(ErrorMessage = "Indica la cantidad.")]
    [Range(-MarketplaceLimits.MaxMovement, MarketplaceLimits.MaxMovement, ErrorMessage = "La cantidad debe estar entre -100 000 y 100 000.")]
    public int? Quantity { get; set; }

    [Required(ErrorMessage = "Indica el motivo del movimiento."), StringLength(MarketplaceLimits.MaxReason)]
    public string? Reason { get; set; }
}

// M5
public class StoreOrdersViewModel
{
    public required StoreDto Store { get; init; }
    public required IReadOnlyList<OrderDto> Orders { get; init; }
}

// M4
public class CatalogViewModel
{
    public StoreDto? Store { get; set; }
    public IReadOnlyList<ProductDto> Products { get; set; } = [];
    public List<CatalogLine> Items { get; set; } = [];

    /// <summary>Generada al abrir el catálogo: si el formulario se envía dos veces, se crea un solo pedido.</summary>
    [Required, StringLength(100)]
    public string IdempotencyKey { get; set; } = "";

    [StringLength(MarketplaceLimits.MaxReason)]
    public string? Notes { get; set; }
}

public class CatalogLine
{
    public Guid ProductId { get; set; }
    [Range(0, 1000, ErrorMessage = "La cantidad por producto debe estar entre 0 y 1000.")]
    public int Quantity { get; set; }
}
