using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.DependencyInjection;
using VetPlatform.Domain.Entities.Identity;
using VetPlatform.Domain.Interfaces.Repositories;

namespace VetPlatform.Infrastructure.Security;

/// <summary>
/// PBI-02 (#19): valida la cookie de sesión en cada petición contra la base de datos, para que el logout
/// y la suspensión surtan efecto de inmediato aunque alguien conserve una copia de la cookie.
/// El sello es <see cref="User.UpdatedAt"/>: cualquier cambio de la cuenta (logout, suspensión, verificación)
/// invalida las sesiones emitidas antes, sin agregar columnas al esquema.
/// </summary>
public static class CookieSession
{
    public const string StampClaim = "session_stamp";

    public static string StampOf(User user) => user.UpdatedAt.UtcTicks.ToString();

    public static bool IsValid(User? user, string? stamp) =>
        user is { IsSuspended: false } && stamp == StampOf(user);

    public static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        var principal = context.Principal;
        User? user = null;
        if (Guid.TryParse(principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            user = await context.HttpContext.RequestServices.GetRequiredService<IUserRepository>()
                .GetWithRolesAsync(userId, context.HttpContext.RequestAborted);

        if (IsValid(user, principal?.FindFirstValue(StampClaim))) return;

        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }
}
