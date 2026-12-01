using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using VetPlatform.Domain.Entities.Clinical;
using VetPlatform.Domain.Entities.Identity;
using VetPlatform.Domain.Enums;
using VetPlatform.Infrastructure.Data;
using VetPlatform.Infrastructure.Security;

namespace VetPlatform.Web.Tests;

/// <summary>T19 (#105): páginas de PBI #59 (reporte) y PBI #60 (tablero).</summary>
public class T19ReportsWebTests : IClassFixture<VetPlatformWebFactory>
{
    private readonly VetPlatformWebFactory _factory;
    public T19ReportsWebTests(VetPlatformWebFactory factory) => _factory = factory;

    private async Task<HttpClient> Login(UserRole role)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = new User { Email = $"qa-{Guid.NewGuid():N}@test.com", FullName = "Personal QA", IsVerified = true,
            PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().Hash("Secreta1") };
        user.UserRoles.Add(new UserRoleAssignment { UserId = user.Id, Role = role });
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var client = WebTestHelpers.CreateClient(_factory);
        var (token, _) = await WebTestHelpers.GetFormAsync(client, "/Account/Login");
        Assert.Equal(HttpStatusCode.Redirect, (await client.PostAsync("/Account/Login", WebTestHelpers.Form(token,
            ("Email", user.Email), ("Password", "Secreta1")))).StatusCode);
        return client;
    }

    /// <summary>Una atención con especie única, para que la base compartida no interfiera.</summary>
    private async Task<string> SeedAttention(DateTimeOffset at)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var species = $"Especie{Guid.NewGuid():N}"[..20];
        var owner = new User { Email = $"o-{Guid.NewGuid():N}@test.com", FullName = "Dueño QA", PasswordHash = "x" };
        var vet = new User { Email = $"v-{Guid.NewGuid():N}@test.com", FullName = "Dra. Reporte", PasswordHash = "x" };
        var pet = new Pet { OwnerId = owner.Id, Name = "Toby Reporte", Species = species, QrCode = Pet.GenerateOpaqueQrCode() };
        var record = new ClinicalRecord { PetId = pet.Id };
        db.Users.AddRange(owner, vet); db.Pets.Add(pet); db.ClinicalRecords.Add(record);
        db.Consultations.Add(new Consultation { ClinicalRecordId = record.Id, VetUserId = vet.Id, AttendanceDate = at, RegistrationDate = at, Notes = "n" });
        await db.SaveChangesAsync();
        return species;
    }

    [Theory] // #59 CA05, #60 CA04
    [InlineData(UserRole.ClinicAdmin)]
    [InlineData(UserRole.AttendingVet)]
    [InlineData(UserRole.PetOwner)]
    public async Task Only_platform_admin_can_open_dashboard_report_and_export(UserRole role)
    {
        using var client = await Login(role);
        foreach (var url in new[] { "/Reports", "/Reports/Attentions", "/Reports/Export?from=2026-10-01&to=2026-10-31" })
        {
            var response = await client.GetAsync(url);
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Contains("AccessDenied", response.Headers.Location!.ToString());
        }
        Assert.DoesNotContain("/Reports", await client.GetStringAsync("/"));
    }

    [Fact] // #60 CA01
    public async Task Admin_sees_the_three_indicators_and_nav_link()
    {
        using var client = await Login(UserRole.PlatformAdmin);
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/Reports"));
        Assert.Contains("Citas atendidas", html); Assert.Contains("Citas pendientes", html); Assert.Contains("Mascotas activas", html);
        Assert.Contains("data-indicator=\"active-pets\"", html);
        Assert.Contains("href=\"/Reports\"", await client.GetStringAsync("/"));
    }

    [Fact] // #59 CA01, CA02, CA04
    public async Task Admin_filters_report_and_export_contains_the_same_rows()
    {
        var species = await SeedAttention(new DateTimeOffset(2026, 9, 15, 10, 0, 0, TimeSpan.FromHours(-6)));
        using var client = await Login(UserRole.PlatformAdmin);
        var query = $"from=2026-09-01&to=2026-09-30&species={species}";
        var html = WebUtility.HtmlDecode(await client.GetStringAsync($"/Reports/Attentions?{query}"));
        Assert.Contains("1 atención(es) encontrada(s)", html);
        Assert.Contains("Toby Reporte", html); Assert.Contains("Dra. Reporte", html); Assert.Contains("15/09/2026 10:00", html);

        var export = await client.GetAsync($"/Reports/Export?{query}");
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        Assert.Equal("text/csv", export.Content.Headers.ContentType!.MediaType);
        var csv = Encoding.UTF8.GetString(await export.Content.ReadAsByteArrayAsync()).TrimStart('﻿');
        Assert.Equal(new[] { "Fecha,Mascota,Especie,Veterinario,Tipo", $"15/09/2026 10:00,Toby Reporte,{species},Dra. Reporte,Rutina" },
            csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact] // #59 CA03
    public async Task Period_without_attentions_shows_clear_message_and_invalid_period_is_rejected()
    {
        var species = await SeedAttention(new DateTimeOffset(2026, 9, 15, 10, 0, 0, TimeSpan.FromHours(-6)));
        using var client = await Login(UserRole.PlatformAdmin);
        var empty = WebUtility.HtmlDecode(await client.GetStringAsync($"/Reports/Attentions?from=2026-08-01&to=2026-08-31&species={species}"));
        Assert.Contains("No hay atenciones registradas para el período y los filtros seleccionados.", empty);
        Assert.DoesNotContain("<table", empty);

        var inverted = await client.GetAsync("/Reports/Attentions?from=2026-09-30&to=2026-09-01");
        Assert.Equal(HttpStatusCode.BadRequest, inverted.StatusCode);
        Assert.Contains("La fecha inicial no puede ser posterior a la fecha final.", WebUtility.HtmlDecode(await inverted.Content.ReadAsStringAsync()));
    }
}
