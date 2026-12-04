using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VetPlatform.Domain.Entities.Clinical;
using VetPlatform.Domain.Entities.Emergency;
using VetPlatform.Domain.Entities.Identity;
using VetPlatform.Domain.Enums;
using VetPlatform.Infrastructure.Data;
using VetPlatform.Infrastructure.Security;

namespace VetPlatform.Web.Tests;

/// <summary>Feature #13 Emergencias, PBIs E1–E3, sobre HTTP real (cookie + antiforgery).</summary>
public class EmergencyCareWebTests : IClassFixture<VetPlatformWebFactory>
{
    private readonly VetPlatformWebFactory _factory;
    public EmergencyCareWebTests(VetPlatformWebFactory factory) => _factory = factory;

    private async Task<(HttpClient Client, Guid User)> Login(UserRole role, bool verified = true)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = new User { Email = $"er-{Guid.NewGuid():N}@test.com", FullName = "Dr. Urgencias QA", IsVerified = verified,
            PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().Hash("Secreta1") };
        user.UserRoles.Add(new UserRoleAssignment { UserId = user.Id, Role = role });
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var client = WebTestHelpers.CreateClient(_factory);
        var (token, _) = await WebTestHelpers.GetFormAsync(client, "/Account/Login");
        Assert.Equal(HttpStatusCode.Redirect, (await client.PostAsync("/Account/Login", WebTestHelpers.Form(token,
            ("Email", user.Email), ("Password", "Secreta1")))).StatusCode);
        return (client, user.Id);
    }

    private async Task<(Pet Pet, Guid Owner)> SeedPet()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var owner = new User { Email = $"o-{Guid.NewGuid():N}@test.com", FullName = "Dueña QA", PasswordHash = "x" };
        var vet = new User { Email = $"v-{Guid.NewGuid():N}@test.com", FullName = "Regente QA", PasswordHash = "x" };
        var pet = new Pet { OwnerId = owner.Id, Name = "Rocky Urgencia", Species = "Perro", Breed = "Boxer", QrCode = Pet.GenerateOpaqueQrCode() };
        var record = new ClinicalRecord { PetId = pet.Id };
        db.Users.AddRange(owner, vet); db.Pets.Add(pet); db.ClinicalRecords.Add(record);
        db.Consultations.Add(new Consultation { ClinicalRecordId = record.Id, VetUserId = vet.Id, AttendanceDate = DateTimeOffset.UtcNow.AddDays(-3),
            RegistrationDate = DateTimeOffset.UtcNow.AddDays(-3), Notes = "NOTA-CLINICA-PRIVADA" });
        await db.SaveChangesAsync();
        return (pet, owner.Id);
    }

    private static async Task<HttpResponseMessage> RequestAccess(HttpClient client, string code, string reason)
    {
        var (token, _) = await WebTestHelpers.GetFormAsync(client, $"/EmergencyCare?code={code}");
        return await client.PostAsync("/EmergencyCare/RequestAccess", WebTestHelpers.Form(token, ("code", code), ("Reason", reason)));
    }

    [Theory]
    [InlineData(UserRole.AttendingVet)]
    [InlineData(UserRole.PetOwner)]
    [InlineData(UserRole.PlatformAdmin)]
    public async Task Only_emergency_vets_can_open_the_emergency_pages(UserRole role)
    {
        var (client, _) = await Login(role);
        using (client)
        {
            var response = await client.GetAsync("/EmergencyCare");
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Contains("AccessDenied", response.Headers.Location!.ToString());
        }
        var anonymous = await WebTestHelpers.CreateClient(_factory).GetAsync("/EmergencyCare");
        Assert.Contains("/Account/Login", anonymous.Headers.Location!.ToString());
    }

    [Fact] // E1
    public async Task Qr_lookup_shows_only_minimal_summary_and_unknown_code_is_reported()
    {
        var (pet, _) = await SeedPet();
        var (client, _) = await Login(UserRole.EmergencyVet);
        using (client)
        {
            Assert.Contains("href=\"/EmergencyCare\"", await client.GetStringAsync("/"));
            var html = WebUtility.HtmlDecode(await client.GetStringAsync($"/EmergencyCare?code={pet.QrCode}"));
            Assert.Contains("Rocky Urgencia", html); Assert.Contains("Perro · Boxer", html);
            Assert.DoesNotContain("NOTA-CLINICA-PRIVADA", html);
            var unknown = await client.GetAsync("/EmergencyCare?code=no-existe");
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
            Assert.Contains("Mascota no encontrada.", WebUtility.HtmlDecode(await unknown.Content.ReadAsStringAsync()));
        }
    }

    [Fact] // E2 + E3
    public async Task Verified_vet_requests_access_registers_attendance_and_it_appears_in_the_record()
    {
        var (pet, owner) = await SeedPet();
        var (client, vet) = await Login(UserRole.EmergencyVet);
        using (client)
        {
            var shortReason = await RequestAccess(client, pet.QrCode, "corto");
            Assert.Equal(HttpStatusCode.BadRequest, shortReason.StatusCode);

            var granted = await RequestAccess(client, pet.QrCode, "Atropellamiento, requiere historial");
            Assert.Equal(HttpStatusCode.Redirect, granted.StatusCode);
            var attendUrl = granted.Headers.Location!.ToString();
            Assert.StartsWith("/EmergencyCare/Attend/", attendUrl);

            var page = WebUtility.HtmlDecode(await client.GetStringAsync(attendUrl));
            Assert.Contains("Acceso vigente", page); Assert.Contains("Rocky Urgencia", page);
            Assert.Contains("NOTA-CLINICA-PRIVADA", WebUtility.HtmlDecode(await client.GetStringAsync($"/Pets/Details/{pet.Id}"))); // temporary read access works

            var (token, _) = await WebTestHelpers.GetFormAsync(client, attendUrl);
            var now = DateTime.UtcNow.AddHours(-6).AddMinutes(-10).ToString("yyyy-MM-ddTHH:mm");
            var missing = await client.PostAsync(attendUrl, WebTestHelpers.Form(token, ("AttendanceDate", now), ("Findings", ""), ("Actions", "")));
            Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
            var future = await client.PostAsync(attendUrl, WebTestHelpers.Form(token,
                ("AttendanceDate", DateTime.UtcNow.AddHours(-6).AddDays(1).ToString("yyyy-MM-ddTHH:mm")), ("Findings", "Fractura"), ("Actions", "Inmovilización")));
            Assert.Equal(HttpStatusCode.BadRequest, future.StatusCode);
            Assert.Contains("no puede estar en el futuro", WebUtility.HtmlDecode(await future.Content.ReadAsStringAsync()));

            var saved = await client.PostAsync(attendUrl, WebTestHelpers.Form(token,
                ("AttendanceDate", now), ("Findings", "Fractura de radio"), ("Actions", "Inmovilización"), ("Instructions", "Control con regente")));
            Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
            Assert.Equal($"/Pets/Details/{pet.Id}", saved.Headers.Location!.ToString());
            var record = WebUtility.HtmlDecode(await client.GetStringAsync(saved.Headers.Location.ToString()));
            Assert.Contains("Fractura de radio", record);
            Assert.Contains("Volver a urgencias", record);
            Assert.DoesNotContain("Volver a mis pacientes", record); // that page is AttendingVet-only
        }
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var access = await db.EmergencyAccesses.SingleAsync(a => a.PetId == pet.Id);
        Assert.Equal(vet, access.VetUserId);
        Assert.Equal(1, await db.EmergencyAttendances.CountAsync(a => a.EmergencyAccessId == access.Id));
        Assert.True(await db.Notifications.AnyAsync(n => n.RecipientUserId == owner && n.RelatedEntityType == "EmergencyAccess"));
        Assert.True(await db.Notifications.AnyAsync(n => n.RecipientUserId == owner && n.RelatedEntityType == "EmergencyAttendance"));
    }

    [Fact] // E2 CA03
    public async Task Unverified_vet_is_denied_and_no_access_is_created()
    {
        var (pet, _) = await SeedPet();
        var (client, _) = await Login(UserRole.EmergencyVet, verified: false);
        using (client)
        {
            var denied = await RequestAccess(client, pet.QrCode, "Paciente politraumatizado ingresado");
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            Assert.Contains("Acceso urgente no autorizado", WebUtility.HtmlDecode(await denied.Content.ReadAsStringAsync()));
        }
        using var scope = _factory.Services.CreateScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<AppDbContext>().EmergencyAccesses.AnyAsync(a => a.PetId == pet.Id));
    }

    [Fact] // E2 CA04 + E3 CA04
    public async Task Expired_or_foreign_access_cannot_be_used()
    {
        var (pet, _) = await SeedPet();
        var (client, vet) = await Login(UserRole.EmergencyVet);
        var expired = new EmergencyAccess { PetId = pet.Id, VetUserId = vet, Reason = "Acceso antiguo de prueba",
            GrantedAt = DateTimeOffset.UtcNow.AddHours(-3), ExpiresAt = DateTimeOffset.UtcNow.AddHours(-1) };
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.EmergencyAccesses.Add(expired);
            await db.SaveChangesAsync();
        }
        var url = $"/EmergencyCare/Attend/{expired.Id}";
        using (client)
        {
            var page = WebUtility.HtmlDecode(await client.GetStringAsync(url));
            Assert.Contains("ya no está vigente", page);
            Assert.DoesNotContain("Registrar atención</button>", page);
            var expiredRead = await client.GetAsync($"/Pets/Details/{pet.Id}");
            Assert.Equal(HttpStatusCode.NotFound, expiredRead.StatusCode);
            Assert.DoesNotContain("NOTA-CLINICA-PRIVADA", WebUtility.HtmlDecode(await expiredRead.Content.ReadAsStringAsync()));

            var (token, _) = await WebTestHelpers.GetFormAsync(client, "/EmergencyCare");
            var post = await client.PostAsync(url, WebTestHelpers.Form(token,
                ("AttendanceDate", DateTime.UtcNow.AddHours(-6).ToString("yyyy-MM-ddTHH:mm")), ("Findings", "x"), ("Actions", "y")));
            Assert.Equal(HttpStatusCode.Forbidden, post.StatusCode);
        }
        var (other, _) = await Login(UserRole.EmergencyVet);
        using (other) Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(url)).StatusCode);

        using var check = _factory.Services.CreateScope();
        Assert.False(await check.ServiceProvider.GetRequiredService<AppDbContext>().EmergencyAttendances.AnyAsync(a => a.EmergencyAccessId == expired.Id));
    }
}
