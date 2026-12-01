namespace VetPlatform.Application.Features.Marketplace;

/// <summary>Textos en español de los estados de pedido (vistas y notificaciones).</summary>
public static class OrderStatusText
{
    public static string Label(string status) => status switch
    {
        "Pending" => "Pendiente", "Accepted" => "Aceptado", "Rejected" => "Rechazado",
        "InPreparation" => "En preparación", "Delivered" => "Entregado", "Cancelled" => "Cancelado", _ => status,
    };
}
