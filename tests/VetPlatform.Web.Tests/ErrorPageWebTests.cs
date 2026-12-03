using System.Net;

namespace VetPlatform.Web.Tests;

/// <summary>Página de error propia: marca VetPlatform, título y código; /api no se toca.</summary>
public class ErrorPageWebTests : IClassFixture<VetPlatformWebFactory>
{
    private readonly VetPlatformWebFactory _factory;
    public ErrorPageWebTests(VetPlatformWebFactory factory) => _factory = factory;

    [Fact]
    public async Task Ruta_inexistente_muestra_pagina_404_con_marca_y_codigo()
    {
        // Sin sesión, la política global redirige al login; con sesión la ruta inexistente es un 404.
        var client = await WebTestHelpers.RegisterAndLoginAsync(_factory);
        var response = await client.GetAsync("/no-existe/para-nada");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("VetPlatform", html);
        Assert.Contains(">404<", html);
        Assert.Contains("Página no encontrada", html);
        Assert.Contains("Volver al inicio", html);
    }

    [Theory]
    [InlineData("503", HttpStatusCode.ServiceUnavailable, "Servicio no disponible")]
    [InlineData("500", HttpStatusCode.InternalServerError, "Servicio no disponible")]
    [InlineData("200", HttpStatusCode.InternalServerError, "Servicio no disponible")] // no es un código de error → 500
    [InlineData("abc", HttpStatusCode.InternalServerError, "Servicio no disponible")]
    public async Task Pagina_de_error_usa_el_codigo_recibido(string code, HttpStatusCode expected, string title)
    {
        var response = await WebTestHelpers.CreateClient(_factory).GetAsync($"/Home/Error?code={code}");
        Assert.Equal(expected, response.StatusCode);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains(title, html);
        Assert.Contains($">{(int)expected}<", html);
        Assert.DoesNotContain("Exception", html);
    }

    [Fact]
    public async Task Api_inexistente_no_devuelve_la_pagina_html()
    {
        var client = await WebTestHelpers.RegisterAndLoginAsync(_factory);
        var response = await client.GetAsync("/api/no-existe");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.DoesNotContain("VetPlatform", await response.Content.ReadAsStringAsync());
    }
}
