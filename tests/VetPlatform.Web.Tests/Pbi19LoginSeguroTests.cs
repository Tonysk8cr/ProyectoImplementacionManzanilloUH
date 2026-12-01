using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VetPlatform.Infrastructure.Data;
using static VetPlatform.Web.Tests.WebTestHelpers;

namespace VetPlatform.Web.Tests;

/// <summary>PBI-02 (#19) Inicio de sesión seguro, probado como lo vive el navegador (cookie + antiforgery).</summary>
public class Pbi19LoginSeguroTests : IClassFixture<VetPlatformWebFactory>
{
    private const string AuthCookie = ".AspNetCore.Cookies";
    private readonly VetPlatformWebFactory _factory;

    public Pbi19LoginSeguroTests(VetPlatformWebFactory factory) => _factory = factory;

    private static async Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password, string? returnUrl = null)
    {
        var url = returnUrl is null ? "/Account/Login" : $"/Account/Login?returnUrl={Uri.EscapeDataString(returnUrl)}";
        var (token, _) = await GetFormAsync(client, url);
        return await client.PostAsync(url, Form(token, ("Email", email), ("Password", password)));
    }

    private static string? AuthCookieOf(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? cookies.FirstOrDefault(c => c.StartsWith(AuthCookie + "=") && !c.StartsWith(AuthCookie + "=;"))
            : null;

    /// <summary>Envía la cookie de sesión "robada" desde un cliente distinto (sin el contenedor de cookies del original).</summary>
    private async Task<HttpResponseMessage> GetWithCookieAsync(string url, string setCookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("Cookie", setCookie.Split(';')[0]);
        return await CreateClient(_factory).SendAsync(request);
    }

    private static async Task LogoutAsync(HttpClient client)
    {
        var (token, _) = await GetFormAsync(client, "/Pets");
        var response = await client.PostAsync("/Account/Logout", Form(token));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    private async Task SuspendAsync(string email)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.Users.SingleAsync(u => u.Email == email)).IsSuspended = true;
        await db.SaveChangesAsync();
    }

    /// <summary>HTML con entidades decodificadas (Razor codifica "á" como "&amp;#xE1;").</summary>
    private static async Task<string> HtmlOf(HttpResponseMessage response) =>
        WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

    private static void AssertRedirectsToLogin(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Account/Login", response.Headers.Location!.ToString());
    }

    // ---------- CA01 ----------

    [Fact]
    public async Task CA01_login_valido_emite_cookie_httponly_y_da_acceso_a_funciones_protegidas()
    {
        var client = CreateClient(_factory);
        var email = await RegisterOwnerAsync(client);

        var response = await LoginAsync(client, email, "Secreta1");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Pets", response.Headers.Location!.ToString());
        var cookie = AuthCookieOf(response);
        Assert.NotNull(cookie);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Pets")).StatusCode);
    }

    [Fact]
    public async Task CA01_returnUrl_local_se_respeta_y_uno_externo_se_ignora()
    {
        var client = CreateClient(_factory);
        var email = await RegisterOwnerAsync(client);

        var local = await LoginAsync(client, email, "Secreta1", "/OwnerProfile");
        Assert.Equal("/OwnerProfile", local.Headers.Location!.ToString());

        var other = CreateClient(_factory);
        var external = await LoginAsync(other, email, "Secreta1", "https://evil.example.com/robo");
        Assert.Equal(HttpStatusCode.Redirect, external.StatusCode);
        Assert.DoesNotContain("evil", external.Headers.Location!.ToString());
    }

    // ---------- CA02 / CA04 ----------

    [Fact]
    public async Task CA02_CA04_contrasena_incorrecta_no_autentica_ni_expone_la_contrasena_ni_detalles_internos()
    {
        var client = CreateClient(_factory);
        var email = await RegisterOwnerAsync(client);

        var response = await LoginAsync(client, email, "ClaveEquivocada9");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(AuthCookieOf(response));
        var html = await HtmlOf(response);
        Assert.Contains("Credenciales inválidas.", html);
        Assert.DoesNotContain("ClaveEquivocada9", html);
        Assert.DoesNotContain("Exception", html);
        Assert.DoesNotContain("   at ", html); // sin stack trace
        AssertRedirectsToLogin(await client.GetAsync("/Pets"));
    }

    [Fact]
    public async Task CA04_correo_inexistente_muestra_el_mismo_mensaje_que_contrasena_incorrecta()
    {
        var client = CreateClient(_factory);
        var email = await RegisterOwnerAsync(client);

        var wrong = await HtmlOf(await LoginAsync(client, email, "ClaveEquivocada9"));
        var unknown = await HtmlOf(await LoginAsync(client, "nadie" + email, "ClaveEquivocada9"));

        Assert.Contains("Credenciales inválidas.", wrong);
        Assert.Contains("Credenciales inválidas.", unknown);
    }

    // ---------- CA03 ----------

    [Theory]
    [InlineData("/Pets")]
    [InlineData("/Pets/Create")]
    [InlineData("/OwnerProfile")]
    [InlineData("/MyAppointments")]
    [InlineData("/MyReminders")]
    [InlineData("/ClinicAppointments")]
    public async Task CA03_sin_sesion_las_funciones_protegidas_redirigen_al_login(string url)
    {
        AssertRedirectsToLogin(await CreateClient(_factory).GetAsync(url));
    }

    [Fact]
    public async Task CA03_una_cookie_falsificada_no_da_acceso()
    {
        AssertRedirectsToLogin(await GetWithCookieAsync("/Pets", $"{AuthCookie}=CfDJ8-cookie-inventada"));
    }

    // ---------- CA05 ----------

    [Fact]
    public async Task CA05_cuenta_suspendida_no_puede_iniciar_sesion_y_ve_mensaje_comprensible()
    {
        var client = CreateClient(_factory);
        var email = await RegisterOwnerAsync(client);
        await SuspendAsync(email);

        var response = await LoginAsync(client, email, "Secreta1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(AuthCookieOf(response));
        Assert.Contains("La cuenta está suspendida.", await HtmlOf(response));
    }

    /// <summary>Bug corregido: la cookie de un usuario suspendido seguía siendo válida hasta expirar (8 h).</summary>
    [Fact]
    public async Task CA05_suspender_una_cuenta_con_sesion_abierta_corta_su_acceso_en_la_siguiente_peticion()
    {
        var client = CreateClient(_factory);
        var email = await RegisterOwnerAsync(client);
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(client, email, "Secreta1")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Pets")).StatusCode);

        await SuspendAsync(email);

        AssertRedirectsToLogin(await client.GetAsync("/Pets"));
    }

    // ---------- CA06 ----------

    [Fact]
    public async Task CA06_al_cerrar_sesion_las_funciones_protegidas_dejan_de_ser_accesibles()
    {
        var client = await RegisterAndLoginAsync(_factory);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Pets")).StatusCode);

        await LogoutAsync(client);

        AssertRedirectsToLogin(await client.GetAsync("/Pets"));
    }

    /// <summary>Bug corregido: el logout solo borraba la cookie en el navegador; una copia de la cookie
    /// (robada o guardada antes) seguía abriendo la sesión hasta que expirara.</summary>
    [Fact]
    public async Task CA06_una_copia_de_la_cookie_deja_de_servir_despues_del_logout()
    {
        var client = CreateClient(_factory);
        var email = await RegisterOwnerAsync(client);
        var stolen = AuthCookieOf(await LoginAsync(client, email, "Secreta1"));
        Assert.NotNull(stolen);
        Assert.Equal(HttpStatusCode.OK, (await GetWithCookieAsync("/Pets", stolen)).StatusCode);

        await LogoutAsync(client);

        AssertRedirectsToLogin(await GetWithCookieAsync("/Pets", stolen));
    }

    [Fact]
    public async Task CA06_logout_sin_token_antiforgery_se_rechaza()
    {
        var client = await RegisterAndLoginAsync(_factory);

        var response = await client.PostAsync("/Account/Logout", new FormUrlEncodedContent(new Dictionary<string, string>()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Pets")).StatusCode);
    }
}
