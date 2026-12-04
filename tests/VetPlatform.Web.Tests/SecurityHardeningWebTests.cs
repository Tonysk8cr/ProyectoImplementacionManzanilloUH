using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using VetPlatform.Infrastructure.Data;

namespace VetPlatform.Web.Tests;

/// <summary>
/// Endurecimiento de la revisión de seguridad del 2026-12-03: doble envío de formularios,
/// fuerza bruta en login/registro y cabeceras contra clickjacking y MIME sniffing.
/// </summary>
public class SecurityHardeningWebTests : IClassFixture<VetPlatformWebFactory>
{
    private readonly VetPlatformWebFactory _factory;
    public SecurityHardeningWebTests(VetPlatformWebFactory factory) => _factory = factory;

    /// <summary>Riesgo: un doble clic creaba dos consultas, recetas o vacunas, que luego no se pueden borrar.</summary>
    [Fact]
    public async Task Js_bloquea_el_segundo_envio_de_un_formulario_post()
    {
        var js = await (await WebTestHelpers.CreateClient(_factory).GetAsync("/js/site.js")).Content.ReadAsStringAsync();
        Assert.Contains("document.addEventListener(\"submit\"", js);
        Assert.Contains("form.method !== \"post\"", js);   // los filtros GET no se bloquean
        Assert.Contains("if (form.dataset.submitting) { event.preventDefault(); return; }", js);
        Assert.Contains("setTimeout(", js);                // se deshabilita tras armar el envío: no pierde el valor del botón
        Assert.Contains("addEventListener(\"pageshow\"", js); // "Atrás" no deja botones muertos
    }

    /// <summary>Riesgo (prueba móvil 2026-12-03): "Cancelar cita" quedaba bajo "Reprogramar" y se ejecutaba con un toque.
    /// Todo botón .btn-danger pide confirmación; las vistas destructivas usan esa clase.</summary>
    [Fact]
    public async Task Acciones_destructivas_piden_confirmacion()
    {
        var js = await (await WebTestHelpers.CreateClient(_factory).GetAsync("/js/site.js")).Content.ReadAsStringAsync();
        Assert.Contains("event.submitter?.closest(\".btn-danger\")", js);
        Assert.Contains("window.confirm(", js);
        // La confirmación va después del bloqueo de reenvío: el segundo clic no vuelve a preguntar.
        Assert.True(js.IndexOf("if (form.dataset.submitting)", StringComparison.Ordinal) < js.IndexOf("window.confirm(", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Respuestas_llevan_cabeceras_contra_clickjacking_y_mime_sniffing()
    {
        var response = await WebTestHelpers.CreateClient(_factory).GetAsync("/Account/Login");
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
    }

    /// <summary>Riesgo: el login aceptaba intentos ilimitados (fuerza bruta). Desde el 11.º en un minuto por IP responde 429.</summary>
    [Theory]
    [InlineData("/Account/Login")]
    [InlineData("/Account/Register")]
    public async Task Login_y_registro_limitan_intentos_por_ip(string url)
    {
        using var factory = _factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddTransient<IStartupFilter, FakeClientIp>()));
        var client = factory.CreateClient(new() { AllowAutoRedirect = false });

        for (var i = 0; i < 10; i++)
            Assert.NotEqual(HttpStatusCode.TooManyRequests, (await client.PostAsync(url, new FormUrlEncodedContent([]))).StatusCode);

        var blocked = await client.PostAsync(url, new FormUrlEncodedContent([]));
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.Contains("Demasiados intentos", await blocked.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(url)).StatusCode); // ver el formulario no consume intentos
    }

    /// <summary>Bug (prueba manual 2026-12-03): la ficha de una mascota ajena mostraba "Mis mascotas" vacía con 200.
    /// Ajena e inexistente responden igual (404, mismo mensaje), sin revelar qué mascotas existen.</summary>
    [Fact]
    public async Task Mascota_ajena_responde_404_igual_que_una_inexistente()
    {
        var foreign = new VetPlatform.Domain.Entities.Clinical.Pet { OwnerId = Guid.NewGuid(), Name = "AjenaSecreta", Species = "Perro", QrCode = Guid.NewGuid().ToString("N") };
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Pets.Add(foreign);
            await db.SaveChangesAsync();
        }
        using var client = await WebTestHelpers.RegisterAndLoginAsync(_factory);

        var mine = await client.GetAsync($"/Pets/Details/{foreign.Id}");
        var missing = await client.GetAsync($"/Pets/Details/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, mine.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        var html = WebUtility.HtmlDecode(await mine.Content.ReadAsStringAsync());
        Assert.Contains("Mascota no encontrada", WebUtility.HtmlDecode(await missing.Content.ReadAsStringAsync()));
        Assert.Contains("Mascota no encontrada", html);
        Assert.DoesNotContain("AjenaSecreta", html);
        Assert.DoesNotContain("Todavía", html); // ya no aparenta que el dueño no tiene mascotas
    }

    /// <summary>El servidor de pruebas no trae IP de cliente; este filtro simula una.</summary>
    private sealed class FakeClientIp : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((ctx, nextMiddleware) => { ctx.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.7"); return nextMiddleware(); });
            next(app);
        };
    }
}
