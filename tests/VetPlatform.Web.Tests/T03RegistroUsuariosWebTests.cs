using System.Net;
using static VetPlatform.Web.Tests.WebTestHelpers;

namespace VetPlatform.Web.Tests;

/// <summary>T03 (#89): el formulario /Account/Register tal como lo usa el navegador.</summary>
public class T03RegistroUsuariosWebTests : IClassFixture<VetPlatformWebFactory>
{
    private readonly VetPlatformWebFactory _factory;
    public T03RegistroUsuariosWebTests(VetPlatformWebFactory factory) => _factory = factory;

    private static (string, string)[] Datos(string email, string cedula, string password = "Secreta1", string confirm = "Secreta1") =>
    [
        ("FullName", "María López"), ("Email", email), ("IdentificationNumber", cedula),
        ("Phone", "88887777"), ("Password", password), ("ConfirmPassword", confirm),
    ];

    private static string Cedula() => Random.Shared.Next(100_000_000, 999_999_999).ToString();

    private async Task<HttpResponseMessage> Enviar(HttpClient client, params (string, string)[] campos)
    {
        var (token, _) = await GetFormAsync(client, "/Account/Register");
        return await client.PostAsync("/Account/Register", Form(token, campos));
    }

    [Fact]
    public async Task Formulario_tiene_antiforgery_etiquetas_y_autocomplete_de_contrasena_nueva()
    {
        var html = await (await CreateClient(_factory).GetAsync("/Account/Register")).Content.ReadAsStringAsync();

        Assert.False(string.IsNullOrEmpty(AntiforgeryToken(html)));
        Assert.Contains("<label for=\"Email\"", html);
        Assert.Contains("<label for=\"Password\"", html);
        Assert.Contains("autocomplete=\"new-password\"", html);
        Assert.Contains("role=\"alert\"", html);
    }

    // TC01
    [Fact]
    public async Task Registro_valido_redirige_al_login()
    {
        var r = await Enviar(CreateClient(_factory), Datos($"web{Guid.NewGuid():N}@test.com", Cedula()));

        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains("/Account/Login", r.Headers.Location!.ToString());
    }

    // TC02
    [Fact]
    public async Task Formulario_vacio_muestra_mensajes_y_no_redirige()
    {
        var r = await Enviar(CreateClient(_factory));
        var html = WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("El correo electrónico es obligatorio.", html);
        Assert.Contains("La contraseña es obligatoria.", html);
        Assert.Contains("La identificación (cédula) es obligatoria.", html);
        Assert.Contains("El teléfono es obligatorio.", html);
    }

    [Fact]
    public async Task Campos_con_error_quedan_marcados_y_enlazados_a_su_mensaje_para_lectores_de_pantalla()
    {
        var html = await (await Enviar(CreateClient(_factory))).Content.ReadAsStringAsync();
        string Input(string id) => System.Text.RegularExpressions.Regex.Match(html, $"<input[^>]*id=\"{id}\"[^>]*>").Value;

        Assert.Contains("aria-invalid=\"true\"", Input("Email"));
        Assert.Contains("aria-describedby=\"Email-error\"", Input("Email"));
        Assert.Contains("id=\"Email-error\"", html);
        Assert.Contains("aria-describedby=\"password-hint Password-error\"", Input("Password"));
        Assert.Contains("aria-required=\"true\"", Input("FullName"));
        Assert.DoesNotContain("aria-required", Input("Address"));
        Assert.DoesNotContain("aria-invalid", Input("Address"));
    }

    [Fact]
    public async Task Confirmacion_distinta_muestra_mensaje_y_no_reenvia_la_contrasena_en_el_html()
    {
        var r = await Enviar(CreateClient(_factory), Datos($"web{Guid.NewGuid():N}@test.com", Cedula(), "Secreta1", "Distinta9"));
        var html = WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("Las contraseñas no coinciden.", html);
        Assert.DoesNotContain("Secreta1", html);
        Assert.DoesNotContain("Distinta9", html);
    }

    // TC03 + bug del correo con espacios (antes devolvía 500)
    [Theory]
    [InlineData("igual")]
    [InlineData("espacios")]
    [InlineData("mayusculas")]
    public async Task Correo_duplicado_muestra_mensaje_en_el_formulario(string variante)
    {
        var client = CreateClient(_factory);
        var email = $"dup{Guid.NewGuid():N}@test.com";
        Assert.Equal(HttpStatusCode.Redirect, (await Enviar(client, Datos(email, Cedula()))).StatusCode);

        var duplicado = variante switch { "espacios" => $"  {email}  ", "mayusculas" => email.ToUpperInvariant(), _ => email };
        var r = await Enviar(client, Datos(duplicado, Cedula()));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("El email ya está registrado.", WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Nombre_con_html_se_codifica_y_no_se_ejecuta()
    {
        var campos = Datos("no-valido", Cedula());
        campos[0] = ("FullName", "<script>alert(1)</script>");
        var html = await (await Enviar(CreateClient(_factory), campos)).Content.ReadAsStringAsync();

        Assert.DoesNotContain("<script>alert(1)</script>", html);
        Assert.Contains("&lt;script&gt;", html);
    }
}
