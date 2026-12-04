using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using VetPlatform.Domain.Entities.Organizations;
using VetPlatform.Domain.Entities.Scheduling;
using VetPlatform.Infrastructure.Data;

namespace VetPlatform.Web.Tests;

/// <summary>
/// Regresiones de lo encontrado en las pruebas manuales de F106 (2026-12-03): navbar móvil, cabecera fija,
/// página "no disponible", paginación con filtros y etiqueta de horarios. Cada prueba nombra el fallo que evita.
/// </summary>
public class F106RegressionWebTests : IClassFixture<VetPlatformWebFactory>
{
    private readonly VetPlatformWebFactory _factory;
    public F106RegressionWebTests(VetPlatformWebFactory factory) => _factory = factory;

    private async Task<string> Asset(string path)
    {
        var response = await WebTestHelpers.CreateClient(_factory).GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    /// <summary>Bug: el navbar se amontonaba en celular. Base móvil con menú oculto y escritorio desde 992 px.</summary>
    [Fact]
    public async Task Css_navbar_es_mobile_first_con_menu_plegable()
    {
        var css = await Asset("/css/site.css");
        Assert.Contains(".js .nav-menu:not(.is-open) { display: none; }", css);
        Assert.Matches(new Regex(@"@media \(min-width: 992px\) \{[^@]*\.js \.nav-toggle \{ display: none; \}"), css);
        Assert.Matches(new Regex(@"@media \(min-width: 992px\) \{[^@]*\.nav-menu, \.js \.nav-menu:not\(\.is-open\) \{ display: contents; \}"), css);
        Assert.DoesNotMatch(new Regex(@"@media \(max-width: 600px\) \{[^}]*\.navbar"), css); // la regla vieja de escritorio-primero
    }

    /// <summary>Bug: en escritorio la cabecera fija podía ocupar dos filas. Solo es fija en celular.</summary>
    [Fact]
    public async Task Css_cabecera_fija_solo_en_celular()
    {
        var css = await Asset("/css/site.css");
        Assert.Contains("position: sticky;", css);
        Assert.Matches(new Regex(@"@media \(min-width: 992px\) \{\s*\.site-header \{ position: static; \}"), css);
    }

    /// <summary>Bug: el botón "Volver a clínicas" de la página no disponible quedaba descentrado.</summary>
    [Fact]
    public async Task Css_boton_de_estado_vacio_centrado()
    {
        Assert.Contains(".empty-state .action-row { justify-content: center; }", await Asset("/css/site.css"));
    }

    /// <summary>Bug (prueba móvil 2026-12-03): en 394 px las tablas partían palabras y montos ("aglomer|ante", "₡8 90|0,50").
    /// Las celdas solo cortan palabras que no caben solas; la tabla se desplaza dentro de su contenedor.</summary>
    [Fact]
    public async Task Css_tablas_no_parten_palabras_ni_montos()
    {
        var css = await Asset("/css/site.css");
        Assert.Contains(".table th, .table td { overflow-wrap: break-word;", css);
        Assert.DoesNotMatch(new Regex(@"\.table t[hd][^{]*\{[^}]*overflow-wrap: anywhere"), css);
        Assert.Contains(".appointment-table-wrap { overflow-x: auto; }", css);
    }

    /// <summary>Bug potencial: menú abierto que queda trabado al pasar a escritorio; Escape debe cerrarlo y devolver el foco.</summary>
    [Fact]
    public async Task Js_menu_se_cierra_con_escape_y_al_pasar_a_escritorio()
    {
        var js = await Asset("/js/site.js");
        Assert.Contains("[data-nav-toggle]", js);
        Assert.Contains("event.key === \"Escape\"", js);
        Assert.Contains("navToggle.focus()", js);
        Assert.Contains("matchMedia(\"(min-width: 992px)\")", js);
    }

    /// <summary>Sin JS el menú debe verse: la clase .js la pone un script en el head.</summary>
    [Fact]
    public async Task Layout_marca_js_para_la_mejora_progresiva()
    {
        var html = await Asset("/Account/Login");
        Assert.Contains("document.documentElement.classList.add(\"js\")", html);
    }

    private async Task<Guid> SeedClinicAsync(string name, bool freeSlot = false)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clinic = new Clinic { Name = name, Address = "Alajuela", RepresentativeUserId = Guid.NewGuid() };
        db.Clinics.Add(clinic);
        if (freeSlot)
            db.AvailabilitySlots.Add(new AvailabilitySlot { ClinicId = clinic.Id, VetUserId = Guid.NewGuid(), StartTime = DateTimeOffset.UtcNow.AddDays(3), EndTime = DateTimeOffset.UtcNow.AddDays(3).AddMinutes(30) });
        await db.SaveChangesAsync();
        return clinic.Id;
    }

    /// <summary>Prueba manual 2.11: la página 2 conserva el texto buscado y no repite clínicas.</summary>
    [Fact]
    public async Task Paginacion_conserva_filtros_y_no_repite()
    {
        var tag = "pag" + Guid.NewGuid().ToString("N")[..8];
        for (var i = 0; i < 14; i++) await SeedClinicAsync($"{tag} {i:00}");
        var owner = await WebTestHelpers.RegisterAndLoginAsync(_factory);

        var page1 = WebUtility.HtmlDecode(await owner.GetStringAsync($"/Clinics?q={tag}"));
        Assert.Contains("14 clínicas encontradas", page1);
        Assert.Contains("Página 1 de 2", page1);
        var anchor = Regex.Match(page1, @"<a [^>]*rel=""next""[^>]*>").Value;
        var next = Regex.Match(anchor, @"href=""([^""]+)""").Groups[1].Value;
        Assert.Contains($"q={tag}", next);

        var page2 = WebUtility.HtmlDecode(await owner.GetStringAsync(next));
        Assert.Contains("Página 2 de 2", page2);
        Assert.Contains($"value=\"{tag}\"", page2);
        var names = Regex.Matches(page1 + page2, $@"class=""card-title"">({tag} \d\d)<").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(14, names.Count);
        Assert.Equal(14, names.Distinct().Count());
    }

    /// <summary>Prueba manual 2.6: solo la clínica con horario libre futuro lleva la etiqueta "Horarios disponibles".</summary>
    [Fact]
    public async Task Etiqueta_horarios_disponibles_solo_en_clinicas_con_cupo()
    {
        var tag = "cupo" + Guid.NewGuid().ToString("N")[..8];
        await SeedClinicAsync($"{tag} con", freeSlot: true);
        await SeedClinicAsync($"{tag} sin");
        var owner = await WebTestHelpers.RegisterAndLoginAsync(_factory);

        var all = WebUtility.HtmlDecode(await owner.GetStringAsync($"/Clinics?q={tag}"));
        Assert.Single(Regex.Matches(all, "tag tag-ok"));
        var filtered = WebUtility.HtmlDecode(await owner.GetStringAsync($"/Clinics?q={tag}&disponible=true"));
        Assert.Contains($"{tag} con", filtered);
        Assert.DoesNotContain($"{tag} sin", filtered);
        Assert.Contains("checked=\"checked\"", filtered); // la casilla queda marcada
    }
}
