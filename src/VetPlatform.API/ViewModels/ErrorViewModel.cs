namespace VetPlatform.API.ViewModels;

public class ErrorViewModel
{
    public string? RequestId { get; set; }
    public int StatusCode { get; set; } = 500;

    public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);

    public string Title => StatusCode switch
    {
        400 => "Solicitud no válida",
        403 => "Acceso denegado",
        404 => "Página no encontrada",
        405 => "Acción no permitida",
        _ => "Servicio no disponible",
    };

    public string Message => StatusCode switch
    {
        400 => "No pudimos procesar la solicitud. Revisa los datos e intenta de nuevo.",
        403 => "No tienes permiso para ver esta página.",
        404 => "La página que buscas no existe o fue movida.",
        405 => "Esta acción no está disponible desde aquí.",
        _ => "Estamos teniendo problemas para atender tu solicitud. Intenta de nuevo en unos minutos.",
    };
}
