using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetPlatform.API.ViewModels;

namespace VetPlatform.API.Controllers;

public class HomeController : Controller
{
    /// <summary>Portada de la aplicación.</summary>
    [AllowAnonymous]
    public IActionResult Index() => View();

    /// <summary>Página de error (destino de UseExceptionHandler y de los códigos 4xx/5xx).</summary>
    [AllowAnonymous]
    [IgnoreAntiforgeryToken] // se re-ejecuta con el método original: un error en un POST no debe volverse 400
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error(int? code)
    {
        // Solo códigos de error reales; sin código (excepción o acceso directo) se trata como 500.
        var status = code is >= 400 and <= 599 ? code.Value : StatusCodes.Status500InternalServerError;
        Response.StatusCode = status;
        return View(new ErrorViewModel { StatusCode = status, RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
