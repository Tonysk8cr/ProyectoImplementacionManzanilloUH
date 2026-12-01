using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VetPlatform.Infrastructure.Data;

namespace VetPlatform.Web.Tests;

/// <summary>Nombres con tildes, ñ y apóstrofes se guardan y se muestran sin alterarse.
/// Los caracteres raros ("JosÃ©") vienen de scripts SQL cargados sin -f 65001, no de la app.</summary>
public class NombresConAcentosWebTests : IClassFixture<VetPlatformWebFactory>
{
    private readonly VetPlatformWebFactory _factory;
    public NombresConAcentosWebTests(VetPlatformWebFactory factory) => _factory = factory;

    [Fact]
    public async Task Owner_and_pet_names_with_accents_and_apostrophes_round_trip()
    {
        const string ownerName = "José Ñúñez O'Brien";
        const string petName = "Lúa D'Artagnan";
        var client = WebTestHelpers.CreateClient(_factory);
        var email = $"acentos{Guid.NewGuid():N}@test.com";
        var (token, _) = await WebTestHelpers.GetFormAsync(client, "/Account/Register");
        Assert.Equal(HttpStatusCode.Redirect, (await client.PostAsync("/Account/Register", WebTestHelpers.Form(token,
            ("FullName", ownerName), ("Email", email), ("IdentificationNumber", Random.Shared.Next(100_000_000, 999_999_999).ToString()),
            ("Phone", "88887777"), ("Address", "San José"), ("Password", "Secreta1"), ("ConfirmPassword", "Secreta1")))).StatusCode);
        (token, _) = await WebTestHelpers.GetFormAsync(client, "/Account/Login");
        Assert.Equal(HttpStatusCode.Redirect, (await client.PostAsync("/Account/Login", WebTestHelpers.Form(token,
            ("Email", email), ("Password", "Secreta1")))).StatusCode);

        (token, _) = await WebTestHelpers.GetFormAsync(client, "/Pets/Create");
        var created = await client.PostAsync("/Pets/Create", WebTestHelpers.Form(token, ("Name", petName), ("Species", "Gato")));
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);

        var home = await client.GetAsync("/");
        Assert.Equal("utf-8", home.Content.Headers.ContentType!.CharSet);
        Assert.Contains(ownerName, WebUtility.HtmlDecode(await home.Content.ReadAsStringAsync()));
        var details = WebUtility.HtmlDecode(await client.GetStringAsync(created.Headers.Location!.ToString()));
        Assert.Contains(petName, details);
        Assert.DoesNotContain("Ã", details);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(ownerName, (await db.Users.SingleAsync(u => u.Email == email)).FullName);
        Assert.True(await db.Pets.AnyAsync(p => p.Name == petName));
    }
}
