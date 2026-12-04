using System.Net;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VetPlatform.Domain.Entities.Identity;
using VetPlatform.Domain.Entities.Organizations;
using VetPlatform.Domain.Enums;
using VetPlatform.Infrastructure.Data;
using VetPlatform.Infrastructure.Security;

namespace VetPlatform.Web.Tests;

/// <summary>F106: búsqueda (PBI #21 / T13 #99) y perfil de clínicas (PBI #25 / T15 #101) en MVC.</summary>
public class F106ClinicDirectoryWebTests : IClassFixture<VetPlatformWebFactory>
{
    private readonly VetPlatformWebFactory _factory;
    public F106ClinicDirectoryWebTests(VetPlatformWebFactory factory) => _factory = factory;

    private static string Unique() => "z" + Guid.NewGuid().ToString("N")[..10];

    private async Task<(HttpClient Client, Guid User)> LoginAsync(UserRole role, Guid? orgId = null, Guid? memberOf = null)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = new User { Email = $"f106-{Guid.NewGuid():N}@test.com", FullName = "Dra. " + Unique(), IsVerified = true,
            PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().Hash("Secreta1") };
        user.UserRoles.Add(new UserRoleAssignment { UserId = user.Id, Role = role, OrganizationId = orgId });
        db.Users.Add(user);
        if (memberOf is { } clinic) db.ClinicMembers.Add(new ClinicMember { ClinicId = clinic, UserId = user.Id, JoinedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
        var client = WebTestHelpers.CreateClient(_factory);
        var (token, _) = await WebTestHelpers.GetFormAsync(client, "/Account/Login");
        Assert.Equal(HttpStatusCode.Redirect, (await client.PostAsync("/Account/Login", WebTestHelpers.Form(token, ("Email", user.Email), ("Password", "Secreta1")))).StatusCode);
        return (client, user.Id);
    }

    private async Task<Guid> SeedClinicAsync(string name, string address = "Heredia", VetServiceType[]? services = null, bool hours = false,
        string? email = null, ClinicStatus status = ClinicStatus.Active)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clinic = new Clinic { Name = name, Address = address, Phone = "2222-3333", Email = email, Status = status, RepresentativeUserId = Guid.NewGuid() };
        foreach (var s in services ?? Array.Empty<VetServiceType>()) clinic.Services.Add(new ClinicServiceOffering { ClinicId = clinic.Id, Service = s });
        if (hours) clinic.OpeningHours.Add(new ClinicOpeningHours { ClinicId = clinic.Id, Day = DayOfWeek.Monday, Opens = new(8, 0), Closes = new(17, 0) });
        db.Clinics.Add(clinic);
        await db.SaveChangesAsync();
        return clinic.Id;
    }

    private static async Task<string> Html(HttpResponseMessage r) => WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());

    [Fact]
    public async Task CA01_CA02_busqueda_por_texto_y_servicio_muestra_solo_coincidencias()
    {
        var tag = Unique();
        await SeedClinicAsync($"Clínica {tag} Cirugía", services: new[] { VetServiceType.Cirugia });
        await SeedClinicAsync($"Clínica {tag} Básica", services: new[] { VetServiceType.Consulta });
        var (owner, _) = await LoginAsync(UserRole.PetOwner);
        var html = await Html(await owner.GetAsync($"/Clinics?q={tag}&service=Cirugia"));
        Assert.Contains($"Clínica {tag} Cirugía", html);
        Assert.DoesNotContain($"Clínica {tag} Básica", html);
        Assert.Contains("1 clínica encontrada", html);
    }

    [Fact]
    public async Task CA03_sin_coincidencias_muestra_mensaje_y_conserva_filtros()
    {
        var (owner, _) = await LoginAsync(UserRole.PetOwner);
        var html = await Html(await owner.GetAsync("/Clinics?q=noexiste-xyz&disponible=true"));
        Assert.Contains("No encontramos clínicas con esos criterios", html);
        Assert.Contains("value=\"noexiste-xyz\"", html);
        Assert.Contains("Limpiar filtros", html);
    }

    [Fact]
    public async Task CA04_TC02_resultado_abre_el_perfil_de_la_clinica_seleccionada()
    {
        var tag = Unique();
        var target = await SeedClinicAsync($"Elegida {tag}");
        await SeedClinicAsync($"Otra {tag}");
        var (owner, _) = await LoginAsync(UserRole.PetOwner);
        var search = await Html(await owner.GetAsync($"/Clinics?q=elegida {tag}"));
        var href = Regex.Match(search, @"href=""(/Clinics/[0-9a-f\-]{36})""").Groups[1].Value;
        Assert.Equal($"/Clinics/{target}", href);
        var profile = await Html(await owner.GetAsync(href));
        Assert.Contains($"Elegida {tag}", profile);
        Assert.DoesNotContain($"Otra {tag}", profile);
    }

    [Fact]
    public async Task CA05_entradas_invalidas_responden_200_sin_detalles_internos()
    {
        var (owner, _) = await LoginAsync(UserRole.PetOwner);
        var response = await owner.GetAsync("/Clinics?q=%3Cscript%3Ealert(1)%3C%2Fscript%3E&service=999&page=abc&disponible=quizas");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("<script>alert(1)", raw);
        Assert.DoesNotContain("Exception", raw);
        Assert.DoesNotContain("at VetPlatform", raw);
        var largo = await owner.GetAsync("/Clinics?q=" + new string('a', 3000));
        Assert.Equal(HttpStatusCode.OK, largo.StatusCode);
    }

    [Fact]
    public async Task Navbar_tiene_boton_de_menu_accesible_y_grupo_de_cuenta()
    {
        var anonymous = await WebTestHelpers.CreateClient(_factory).GetStringAsync("/");
        Assert.Contains("aria-controls=\"nav-menu\"", anonymous);
        Assert.Contains("aria-expanded=\"false\"", anonymous);
        Assert.Contains("id=\"nav-menu\"", anonymous);
        Assert.Matches(new Regex("class=\"nav-account\">\\s*<a [^>]*href=\"/Account/Login\""), anonymous);

        var (owner, _) = await LoginAsync(UserRole.PetOwner);
        var html = WebUtility.HtmlDecode(await owner.GetStringAsync("/Clinics"));
        Assert.Matches(new Regex("class=\"nav-account\">\\s*<span class=\"nav-user\""), html);
        Assert.Contains("Cerrar sesión", html);
    }

    [Fact]
    public async Task Anonimo_es_redirigido_al_login()
    {
        var response = await WebTestHelpers.CreateClient(_factory).GetAsync("/Clinics");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Account/Login", response.Headers.Location!.ToString());
    }

    [Fact]
    public async Task TC01_perfil_completo_muestra_contacto_horario_servicios_profesionales_y_agendar()
    {
        var tag = Unique();
        var clinic = await SeedClinicAsync($"Completa {tag}", "San José centro", new[] { VetServiceType.Vacunacion }, hours: true, email: "hola@completa.cr");
        var (vetClient, _) = await LoginAsync(UserRole.AttendingVet, memberOf: clinic);
        vetClient.Dispose();
        using var scope = _factory.Services.CreateScope();
        var vetName = await scope.ServiceProvider.GetRequiredService<AppDbContext>().ClinicMembers.Where(m => m.ClinicId == clinic)
            .Join(scope.ServiceProvider.GetRequiredService<AppDbContext>().Users, m => m.UserId, u => u.Id, (m, u) => u.FullName).SingleAsync();

        var (owner, _) = await LoginAsync(UserRole.PetOwner);
        var html = await Html(await owner.GetAsync($"/Clinics/{clinic}"));
        Assert.Contains($"Completa {tag}", html);
        Assert.Contains("San José centro", html);
        Assert.Contains("mailto:hola@completa.cr", html);
        Assert.Contains("Lunes", html);
        Assert.Contains("08:00–17:00", html);
        Assert.Contains("Cerrado", html);
        Assert.Contains("Vacunación", html);
        Assert.Contains(vetName, html);
        Assert.Contains($"href=\"/Appointments?clinicId={clinic}\"", html);
        Assert.DoesNotContain("Active", html);
    }

    [Fact]
    public async Task B_perfil_incompleto_dice_no_disponible_sin_campos_vacios()
    {
        var clinic = await SeedClinicAsync($"Incompleta {Unique()}", address: "");
        var (owner, _) = await LoginAsync(UserRole.PetOwner);
        var html = await Html(await owner.GetAsync($"/Clinics/{clinic}"));
        Assert.Contains("Horario no disponible", html);
        Assert.Contains("Servicios no disponibles", html);
        Assert.DoesNotContain("<dd></dd>", html);
        Assert.DoesNotContain("Profesionales", html);
    }

    [Fact]
    public async Task C_veterinario_no_ve_el_boton_agendar()
    {
        var clinic = await SeedClinicAsync($"Sin agendar {Unique()}");
        var (vet, _) = await LoginAsync(UserRole.AttendingVet, memberOf: clinic);
        var html = await Html(await vet.GetAsync($"/Clinics/{clinic}"));
        Assert.DoesNotContain("Agendar cita", html);
    }

    [Fact]
    public async Task TC03_clinica_inexistente_o_suspendida_404_con_mensaje_y_volver()
    {
        var suspended = await SeedClinicAsync($"Suspendida {Unique()}", status: ClinicStatus.Suspended);
        var (owner, _) = await LoginAsync(UserRole.PetOwner);
        foreach (var id in new[] { Guid.NewGuid(), suspended })
        {
            var response = await owner.GetAsync($"/Clinics/{id}");
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            var html = await Html(response);
            Assert.Contains("no está disponible", html);
            Assert.Contains("href=\"/Clinics\"", html);
            Assert.DoesNotContain(id.ToString(), html);
        }
    }

    private static FormUrlEncodedContent ProfileForm(string token, string opens = "08:00", string closes = "17:00", string service = "Cirugia")
    {
        var fields = new List<(string, string)> { ("Address", "Heredia, 100 m norte"), ("Phone", "2260-1111"), ("Email", "info@editada.cr"), ("Services", service) };
        var days = new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" };
        for (var i = 0; i < days.Length; i++)
        {
            fields.Add(($"Days[{i}].Day", days[i]));
            if (i == 0) { fields.Add(($"Days[{i}].Open", "true")); fields.Add(($"Days[{i}].Opens", opens)); fields.Add(($"Days[{i}].Closes", closes)); }
        }
        return WebTestHelpers.Form(token, fields.ToArray());
    }

    [Fact]
    public async Task Admin_edita_el_perfil_y_se_refleja_en_el_perfil_publico()
    {
        var clinic = await SeedClinicAsync($"Editable {Unique()}");
        var (admin, _) = await LoginAsync(UserRole.ClinicAdmin, orgId: clinic);
        Assert.Contains("Editar perfil", await Html(await admin.GetAsync($"/Clinics/{clinic}")));
        var (token, _) = await WebTestHelpers.GetFormAsync(admin, $"/Clinics/{clinic}/profile");
        var post = await admin.PostAsync($"/Clinics/{clinic}/profile", ProfileForm(token));
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);

        var (owner, _) = await LoginAsync(UserRole.PetOwner);
        var html = await Html(await owner.GetAsync($"/Clinics/{clinic}"));
        Assert.Contains("Heredia, 100 m norte", html);
        Assert.Contains("08:00–17:00", html);
        Assert.Contains("Cirugía", html);
        Assert.Contains("info@editada.cr", html);
    }

    [Fact]
    public async Task Horario_invalido_se_rechaza_con_mensaje()
    {
        var clinic = await SeedClinicAsync($"Validada {Unique()}");
        var (admin, _) = await LoginAsync(UserRole.ClinicAdmin, orgId: clinic);
        var (token, _) = await WebTestHelpers.GetFormAsync(admin, $"/Clinics/{clinic}/profile");
        var post = await admin.PostAsync($"/Clinics/{clinic}/profile", ProfileForm(token, opens: "18:00", closes: "09:00"));
        Assert.Equal(HttpStatusCode.BadRequest, post.StatusCode);
        Assert.Contains("cerrar después de abrir", await Html(post));
    }

    [Fact]
    public async Task POST_sin_antiforgery_es_400()
    {
        var clinic = await SeedClinicAsync($"Sin token {Unique()}");
        var (admin, _) = await LoginAsync(UserRole.ClinicAdmin, orgId: clinic);
        var post = await admin.PostAsync($"/Clinics/{clinic}/profile", WebTestHelpers.Form("", ("Address", "x")));
        Assert.Equal(HttpStatusCode.BadRequest, post.StatusCode);
    }

    [Fact]
    public async Task Veterinario_que_intenta_editar_queda_auditado_como_Denied_y_nada_cambia()
    {
        var clinic = await SeedClinicAsync($"Auditada {Unique()}");
        var (vet, vetId) = await LoginAsync(UserRole.AttendingVet, memberOf: clinic);
        var (token, _) = await WebTestHelpers.GetFormAsync(vet, $"/Clinics/{clinic}");
        var post = await vet.PostAsync($"/Clinics/{clinic}/profile", ProfileForm(token));
        Assert.NotEqual(HttpStatusCode.OK, post.StatusCode);
        Assert.False(post.StatusCode == HttpStatusCode.Redirect && post.Headers.Location!.ToString().EndsWith($"/Clinics/{clinic}"));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.AuditLogs.AnyAsync(a => a.ResourceType == "Clinic" && a.ResourceId == clinic.ToString() && a.ActorUserId == vetId && a.Result == "Denied"));
        Assert.False(await db.ClinicServiceOfferings.AnyAsync(s => s.ClinicId == clinic));
    }

    [Fact]
    public async Task Admin_de_otra_clinica_y_dueno_no_pueden_editar()
    {
        var clinic = await SeedClinicAsync($"Ajena {Unique()}");
        var other = await SeedClinicAsync($"Propia {Unique()}");
        var (otherAdmin, _) = await LoginAsync(UserRole.ClinicAdmin, orgId: other);
        var (token, _) = await WebTestHelpers.GetFormAsync(otherAdmin, $"/Clinics/{other}/profile");
        var post = await otherAdmin.PostAsync($"/Clinics/{clinic}/profile", ProfileForm(token));
        Assert.NotEqual(HttpStatusCode.OK, post.StatusCode);
        Assert.False(post.StatusCode == HttpStatusCode.Redirect && post.Headers.Location!.ToString().Contains($"/Clinics/{clinic}"));

        var (owner, _) = await LoginAsync(UserRole.PetOwner);
        var get = await owner.GetAsync($"/Clinics/{clinic}/profile");
        Assert.NotEqual(HttpStatusCode.OK, get.StatusCode);

        using var scope = _factory.Services.CreateScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<AppDbContext>().ClinicServiceOfferings.AnyAsync(s => s.ClinicId == clinic));
    }
}
