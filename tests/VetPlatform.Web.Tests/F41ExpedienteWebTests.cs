using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VetPlatform.Domain.Entities.Identity;
using VetPlatform.Domain.Entities.Organizations;
using VetPlatform.Domain.Enums;
using VetPlatform.Infrastructure.Data;
using VetPlatform.Infrastructure.Security;

namespace VetPlatform.Web.Tests;

/// <summary>F41 / PBI #109 (task #44): formulario web de alta de expediente por el veterinario.</summary>
public class F41ExpedienteWebTests : IClassFixture<VetPlatformWebFactory>
{
    private readonly VetPlatformWebFactory _factory;
    public F41ExpedienteWebTests(VetPlatformWebFactory factory) => _factory = factory;

    /// <summary>Crea un usuario con el rol dado (contraseña "Secreta1") e inicia sesión.</summary>
    private async Task<(HttpClient Client, Guid User)> LoginAsync(UserRole role, bool clinicMember = false)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = new User { Email = $"f41-{Guid.NewGuid():N}@test.com", FullName = "Dra. Expediente", IsVerified = true,
            PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().Hash("Secreta1") };
        user.UserRoles.Add(new UserRoleAssignment { UserId = user.Id, Role = role });
        db.Users.Add(user);
        if (clinicMember)
        {
            var clinic = new Clinic { Name = "Clínica F41", RepresentativeUserId = user.Id };
            db.Clinics.Add(clinic);
            db.ClinicMembers.Add(new ClinicMember { ClinicId = clinic.Id, UserId = user.Id, JoinedAt = DateTimeOffset.UtcNow });
        }
        await db.SaveChangesAsync();
        var client = WebTestHelpers.CreateClient(_factory);
        var (token, _) = await WebTestHelpers.GetFormAsync(client, "/Account/Login");
        Assert.Equal(HttpStatusCode.Redirect, (await client.PostAsync("/Account/Login", WebTestHelpers.Form(token,
            ("Email", user.Email), ("Password", "Secreta1")))).StatusCode);
        return (client, user.Id);
    }

    /// <summary>Dueño registrado con perfil; devuelve su id y cédula.</summary>
    private async Task<(Guid Id, string Cedula)> SeedOwnerAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var owner = new User { Email = $"f41-owner-{Guid.NewGuid():N}@test.com", FullName = "Dueño F41", PasswordHash = "x", IsVerified = true };
        owner.UserRoles.Add(new UserRoleAssignment { UserId = owner.Id, Role = UserRole.PetOwner });
        var cedula = Random.Shared.Next(100_000_000, 999_999_999).ToString();
        db.Users.Add(owner);
        db.OwnerProfiles.Add(new OwnerProfile { UserId = owner.Id, IdentificationNumber = cedula, Phone = "88887777" });
        await db.SaveChangesAsync();
        return (owner.Id, cedula);
    }

    private static FormUrlEncodedContent RecordForm(string token, string owner, string name = "Toby", string species = "Perro", bool consent = true) =>
        WebTestHelpers.Form(token, ("OwnerLookup", owner), ("Name", name), ("Species", species), ("Breed", "Beagle"),
            ("BirthDate", "2022-05-01"), ("OwnerConsent", consent ? "true" : "false"));

    [Fact]
    public async Task Veterinario_registra_expediente_y_ve_el_detalle_y_su_paciente()
    {
        var (client, _) = await LoginAsync(UserRole.AttendingVet, clinicMember: true);
        using (client)
        {
            var (owner, cedula) = await SeedOwnerAsync();
            var home = WebUtility.HtmlDecode(await client.GetStringAsync("/Pets/Patients"));
            Assert.Contains("Nuevo expediente", home);

            var (token, _) = await WebTestHelpers.GetFormAsync(client, "/Pets/NewRecord");
            var post = await client.PostAsync("/Pets/NewRecord", RecordForm(token, cedula));

            Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
            Assert.StartsWith("/Pets/Details/", post.Headers.Location!.ToString());
            Assert.Contains("Toby", WebUtility.HtmlDecode(await client.GetStringAsync(post.Headers.Location)));
            Assert.Contains("Toby", WebUtility.HtmlDecode(await client.GetStringAsync("/Pets/Patients")));
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var pet = await db.Pets.SingleAsync(p => p.OwnerId == owner);
            Assert.Equal(1, await db.ClinicalRecords.CountAsync(r => r.PetId == pet.Id));
        }
    }

    [Fact]
    public async Task Duplicado_y_datos_faltantes_se_rechazan_con_mensaje()
    {
        var (client, _) = await LoginAsync(UserRole.AttendingVet, clinicMember: true);
        using (client)
        {
            var (_, cedula) = await SeedOwnerAsync();
            var (token, _) = await WebTestHelpers.GetFormAsync(client, "/Pets/NewRecord");
            Assert.Equal(HttpStatusCode.Redirect, (await client.PostAsync("/Pets/NewRecord", RecordForm(token, cedula, "Kira", "Gato"))).StatusCode);

            var dup = await client.PostAsync("/Pets/NewRecord", RecordForm(token, cedula, "kira", "gato"));
            Assert.Equal(HttpStatusCode.Conflict, dup.StatusCode);
            Assert.Contains("Ya existe un expediente", WebUtility.HtmlDecode(await dup.Content.ReadAsStringAsync()));

            var missing = await client.PostAsync("/Pets/NewRecord", RecordForm(token, "", "", "", consent: false));
            Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
            var html = WebUtility.HtmlDecode(await missing.Content.ReadAsStringAsync());
            Assert.Contains("El dueño es obligatorio", html);
            Assert.Contains("El nombre es obligatorio.", html);
            Assert.Contains("La especie es obligatoria.", html);
            Assert.Contains("autoriza su acceso", html);

            var unknown = await client.PostAsync("/Pets/NewRecord", RecordForm(token, "000000001"));
            Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
            Assert.Contains("No existe un dueño registrado", WebUtility.HtmlDecode(await unknown.Content.ReadAsStringAsync()));
        }
    }

    [Fact]
    public async Task Solo_el_veterinario_autorizado_accede_y_el_formulario_exige_antiforgery()
    {
        using var anonymous = WebTestHelpers.CreateClient(_factory);
        Assert.Contains("/Account/Login", (await anonymous.GetAsync("/Pets/NewRecord")).Headers.Location!.ToString());

        var (ownerClient, _) = await LoginAsync(UserRole.PetOwner);
        using (ownerClient)
        {
            Assert.Contains("AccessDenied", (await ownerClient.GetAsync("/Pets/NewRecord")).Headers.Location!.ToString());
            Assert.DoesNotContain("Nuevo expediente", WebUtility.HtmlDecode(await ownerClient.GetStringAsync("/Pets")));
        }

        var (noClinic, _) = await LoginAsync(UserRole.AttendingVet);
        using (noClinic)
        {
            var (_, cedula) = await SeedOwnerAsync();
            var (token, _) = await WebTestHelpers.GetFormAsync(noClinic, "/Pets/NewRecord");
            Assert.Equal(HttpStatusCode.Forbidden, (await noClinic.PostAsync("/Pets/NewRecord", RecordForm(token, cedula))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await noClinic.PostAsync("/Pets/NewRecord", RecordForm("", cedula))).StatusCode);
        }
    }
}
