using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using VetPlatform.Application.Common;

namespace VetPlatform.API.Controllers;

/// <summary>
/// Base de los controladores MVC. Traduce el <see cref="Result{T}"/> de la capa Application
/// a errores de <c>ModelState</c>, que las vistas muestran junto a cada campo.
/// </summary>
public abstract class MvcControllerBase : Controller
{
    /// <summary>Identificador del usuario en la sesión (cookie) actual.</summary>
    protected Guid? CurrentUserId =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    /// <summary>Código HTTP de una página que se vuelve a mostrar con el error del servicio.</summary>
    protected static int StatusFor(ErrorType type) => type switch
    {
        ErrorType.NotFound => 404, ErrorType.Forbidden => 403, ErrorType.Conflict => 409, _ => 400,
    };

    protected void AddErrors<T>(Result<T> result)
    {
        foreach (var error in result.Errors)
            ModelState.AddModelError(string.Empty, error);
    }
}
