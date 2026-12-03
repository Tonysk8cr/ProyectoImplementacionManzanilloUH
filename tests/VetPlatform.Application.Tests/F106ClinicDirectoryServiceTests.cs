using Microsoft.EntityFrameworkCore;
using VetPlatform.Application.Common;
using VetPlatform.Application.Features.Organizations;
using VetPlatform.Domain.Common;
using VetPlatform.Domain.Entities.Organizations;
using VetPlatform.Domain.Entities.Scheduling;
using VetPlatform.Domain.Enums;
using VetPlatform.Infrastructure.Data;

namespace VetPlatform.Application.Tests;

/// <summary>F106: búsqueda de clínicas (PBI #21 / T13 #99) y perfil (PBI #25 / T15 #101).</summary>
public class F106ClinicDirectoryServiceTests : IDisposable
{
    private readonly TestFixture _f = new();
    public void Dispose() => _f.Dispose();

    private async Task<Guid> SeedClinicAsync(string name, string address = "", ClinicStatus status = ClinicStatus.Active, Guid? representative = null,
        VetServiceType[]? services = null)
    {
        using var s = _f.NewScope();
        var db = _f.Get<AppDbContext>(s);
        var clinic = new Clinic { Name = name, Address = address, Status = status, RepresentativeUserId = representative ?? Guid.NewGuid(), CreatedAt = _f.Clock.Now };
        foreach (var service in services ?? Array.Empty<VetServiceType>()) clinic.Services.Add(new ClinicServiceOffering { ClinicId = clinic.Id, Service = service });
        db.Clinics.Add(clinic);
        await db.SaveChangesAsync();
        return clinic.Id;
    }

    private async Task AddSlotAsync(Guid clinicId, TimeSpan fromNow, bool booked = false)
    {
        using var s = _f.NewScope();
        var db = _f.Get<AppDbContext>(s);
        db.AvailabilitySlots.Add(new AvailabilitySlot { ClinicId = clinicId, VetUserId = Guid.NewGuid(), StartTime = _f.Clock.Now.Add(fromNow), EndTime = _f.Clock.Now.Add(fromNow).AddMinutes(30), IsBooked = booked });
        await db.SaveChangesAsync();
    }

    private async Task<Result<PagedResult<ClinicSearchItemDto>>> SearchAsOwner(ClinicSearchQuery q)
    {
        _f.CurrentUser.As(await _f.SeedUserAsync(UserRole.PetOwner), UserRole.PetOwner);
        using var s = _f.NewScope();
        return await _f.Get<IClinicDirectoryService>(s).SearchAsync(q);
    }

    private static List<string> Names(Result<PagedResult<ClinicSearchItemDto>> r) => r.Value!.Items.Select(i => i.Name).ToList();

    [Fact]
    public void TextNormalizer_quita_tildes_mayusculas_y_espacios() =>
        Assert.Equal("clinica san jose n", TextNormalizer.Normalize("  Clínica  SAN José Ñ "));

    [Fact]
    public async Task SearchText_se_guarda_normalizado_y_se_actualiza_al_cambiar_la_direccion()
    {
        var id = await SeedClinicAsync("Clínica Ñandú", "Heredia");
        using (var s = _f.NewScope())
        {
            var db = _f.Get<AppDbContext>(s);
            Assert.Equal("clinica nandu heredia", (await db.Clinics.SingleAsync(c => c.Id == id)).SearchText);
            (await db.Clinics.SingleAsync(c => c.Id == id)).Address = "Cartago";
            await db.SaveChangesAsync();
        }
        using var s2 = _f.NewScope();
        var stored = await _f.Get<AppDbContext>(s2).Clinics.Where(c => c.Id == id).Select(c => EF.Property<string>(c, "SearchText")).SingleAsync();
        Assert.Equal("clinica nandu cartago", stored);
    }

    /// <summary>Somee ya tenía clínicas: la migración debe rellenar SearchText o la búsqueda no las encontraría.</summary>
    [Fact]
    public void Migracion_ClinicProfile_rellena_SearchText_de_clinicas_existentes()
    {
        var migration = new VetPlatform.Infrastructure.Data.Migrations.ClinicProfile();
        var sql = migration.UpOperations.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation>().Select(o => o.Sql).ToList();
        var backfill = Assert.Single(sql);
        Assert.Contains("UPDATE Clinics SET SearchText", backfill);
        Assert.Contains("TRANSLATE(LOWER(Name + N' ' + Address)", backfill);
        Assert.Contains("N'áéíóúüñàèìòù', N'aeiouunaeiou'", backfill);
    }

    [Fact]
    public async Task Servicio_repetido_lo_rechaza_la_clave_primaria()
    {
        var id = await SeedClinicAsync("Repetida", services: new[] { VetServiceType.Cirugia });
        using var s = _f.NewScope();
        var db = _f.Get<AppDbContext>(s);
        db.ClinicServiceOfferings.Add(new ClinicServiceOffering { ClinicId = id, Service = VetServiceType.Cirugia });
        await Assert.ThrowsAnyAsync<Exception>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task CA01_CA02_filtra_por_texto_sin_tildes_ni_mayusculas()
    {
        await SeedClinicAsync("Clínica Norte", "Heredia");
        await SeedClinicAsync("Vet Sur", "Cartago");
        Assert.Equal(new[] { "Clínica Norte" }, Names(await SearchAsOwner(new("CLINICA", null, false))));
        Assert.Equal(new[] { "Vet Sur" }, Names(await SearchAsOwner(new("cartago", null, false))));
        Assert.Equal(new[] { "Clínica Norte" }, Names(await SearchAsOwner(new("heredia  clínica", null, false))));
        Assert.Empty((await SearchAsOwner(new("clinica cartago", null, false))).Value!.Items);
    }

    [Fact]
    public async Task CA01_CA02_filtra_por_servicio()
    {
        await SeedClinicAsync("Con cirugía", services: new[] { VetServiceType.Cirugia, VetServiceType.Consulta });
        await SeedClinicAsync("Sin cirugía", services: new[] { VetServiceType.Consulta });
        var result = await SearchAsOwner(new(null, VetServiceType.Cirugia, false));
        Assert.Equal(new[] { "Con cirugía" }, Names(result));
        Assert.Equal(new[] { VetServiceType.Consulta, VetServiceType.Cirugia }, result.Value!.Items[0].Services);
    }

    [Fact]
    public async Task CA01_filtra_con_horarios_disponibles_futuros_y_libres()
    {
        var libre = await SeedClinicAsync("Libre");
        var reservada = await SeedClinicAsync("Reservada");
        var pasada = await SeedClinicAsync("Pasada");
        await AddSlotAsync(libre, TimeSpan.FromDays(1));
        await AddSlotAsync(reservada, TimeSpan.FromDays(1), booked: true);
        await AddSlotAsync(pasada, TimeSpan.FromDays(-1));
        var result = await SearchAsOwner(new(null, null, true));
        Assert.Equal(new[] { "Libre" }, Names(result));
        Assert.True(result.Value!.Items[0].HasAvailability);
    }

    [Fact]
    public async Task Filtros_se_combinan()
    {
        var a = await SeedClinicAsync("Heredia Uno", "Heredia", services: new[] { VetServiceType.Vacunacion });
        await SeedClinicAsync("Heredia Dos", "Heredia");
        await SeedClinicAsync("Cartago Uno", "Cartago", services: new[] { VetServiceType.Vacunacion });
        await AddSlotAsync(a, TimeSpan.FromHours(5));
        Assert.Equal(new[] { "Heredia Uno" }, Names(await SearchAsOwner(new("heredia", VetServiceType.Vacunacion, true))));
    }

    [Fact]
    public async Task Paginacion_de_12_estable_sin_repetidos()
    {
        for (var i = 0; i < 13; i++) await SeedClinicAsync("Igual");
        var p1 = await SearchAsOwner(new(null, null, false, 1));
        var p2 = await SearchAsOwner(new(null, null, false, 2));
        Assert.Equal(13, p1.Value!.TotalCount);
        Assert.Equal(12, p1.Value.Items.Count);
        Assert.Single(p2.Value!.Items);
        Assert.Equal(13, p1.Value.Items.Concat(p2.Value.Items).Select(i => i.Id).Distinct().Count());
    }

    [Fact]
    public async Task CA05_texto_largo_comodines_y_pagina_invalida_no_fallan()
    {
        await SeedClinicAsync("100% Mascotas");
        var largo = await SearchAsOwner(new(new string('a', 5000), (VetServiceType)999, false, -3));
        Assert.True(largo.Success);
        Assert.Equal(1, largo.Value!.Page);
        Assert.Empty(largo.Value.Items);
        Assert.Equal(new[] { "100% Mascotas" }, Names(await SearchAsOwner(new("100%", null, false))));
        Assert.Empty((await SearchAsOwner(new("_%", null, false))).Value!.Items);
    }

    [Fact]
    public async Task Dueno_no_ve_clinicas_suspendidas_en_la_busqueda()
    {
        await SeedClinicAsync("Suspendida Zeta", status: ClinicStatus.Suspended);
        Assert.Empty((await SearchAsOwner(new("zeta", null, false))).Value!.Items);
    }

    [Fact]
    public async Task Anonimo_no_puede_buscar()
    {
        _f.CurrentUser.UserId = null;
        using var s = _f.NewScope();
        Assert.Equal(ErrorType.Forbidden, (await _f.Get<IClinicDirectoryService>(s).SearchAsync(new(null, null, false))).ErrorType);
    }

    private async Task<(Guid Clinic, Guid Admin, Guid Vet)> SeedFullClinicAsync()
    {
        var s0 = await ClinicalScenario.CreateAsync(_f);
        var admin = await _f.SeedUserAsync(UserRole.ClinicAdmin, orgId: s0.ClinicId);
        return (s0.ClinicId, admin, s0.VetId);
    }

    private async Task<Result<bool>> UpdateAs(Guid userId, UserRole role, UpdateClinicProfileCommand cmd)
    {
        _f.CurrentUser.As(userId, role);
        using var s = _f.NewScope();
        return await _f.Get<IClinicDirectoryService>(s).UpdateProfileAsync(cmd);
    }

    private static UpdateClinicProfileCommand Profile(Guid clinic, string? email = "info@clinica.cr", OpeningHoursDto[]? hours = null, VetServiceType[]? services = null) =>
        new(clinic, email, "2222-3333", "Heredia centro",
            hours ?? new[] { new OpeningHoursDto(DayOfWeek.Saturday, new(9, 0), new(12, 0)), new OpeningHoursDto(DayOfWeek.Monday, new(8, 0), new(17, 0)) },
            services ?? new[] { VetServiceType.Vacunacion, VetServiceType.Consulta });

    [Fact]
    public async Task Admin_de_la_clinica_actualiza_y_el_perfil_trae_horario_servicios_y_profesionales()
    {
        var (clinic, admin, vet) = await SeedFullClinicAsync();
        Assert.True((await UpdateAs(admin, UserRole.ClinicAdmin, Profile(clinic))).Success);

        var suspended = await _f.SeedUserAsync(UserRole.AttendingVet);
        using (var s = _f.NewScope())
        {
            var db = _f.Get<AppDbContext>(s);
            (await db.Users.SingleAsync(u => u.Id == suspended)).IsSuspended = true;
            db.ClinicMembers.Add(new ClinicMember { ClinicId = clinic, UserId = suspended, JoinedAt = _f.Clock.Now });
            await db.SaveChangesAsync();
        }

        _f.CurrentUser.As(await _f.SeedUserAsync(UserRole.PetOwner), UserRole.PetOwner);
        using var scope = _f.NewScope();
        var profile = (await _f.Get<IClinicDirectoryService>(scope).GetProfileAsync(clinic)).Value!;
        Assert.Equal("info@clinica.cr", profile.Email);
        Assert.Equal(new[] { DayOfWeek.Monday, DayOfWeek.Saturday }, profile.Hours.Select(h => h.Day));
        Assert.Equal(new[] { VetServiceType.Consulta, VetServiceType.Vacunacion }, profile.Services);
        Assert.Equal(new[] { vet }, profile.Professionals.Select(p => p.Id));
        Assert.True(profile.CanBook);
        Assert.False(profile.CanEditProfile);
        Assert.Equal("clinica central heredia centro", (await _f.Get<AppDbContext>(scope).Clinics.SingleAsync(c => c.Id == clinic)).SearchText);
    }

    [Fact]
    public async Task Segunda_edicion_reemplaza_horario_y_servicios()
    {
        var (clinic, admin, _) = await SeedFullClinicAsync();
        await UpdateAs(admin, UserRole.ClinicAdmin, Profile(clinic));
        var second = await UpdateAs(admin, UserRole.ClinicAdmin, Profile(clinic, email: null,
            hours: new[] { new OpeningHoursDto(DayOfWeek.Monday, new(10, 0), new(14, 0)) }, services: new[] { VetServiceType.Cirugia }));
        Assert.True(second.Success);
        using var s = _f.NewScope();
        var profile = (await _f.Get<IClinicDirectoryService>(s).GetProfileAsync(clinic)).Value!;
        Assert.Null(profile.Email);
        Assert.Equal(new OpeningHoursDto(DayOfWeek.Monday, new(10, 0), new(14, 0)), Assert.Single(profile.Hours));
        Assert.Equal(VetServiceType.Cirugia, Assert.Single(profile.Services));
    }

    [Fact]
    public async Task Perfil_incompleto_devuelve_listas_vacias_y_email_null()
    {
        var id = await SeedClinicAsync("Vacía");
        _f.CurrentUser.As(await _f.SeedUserAsync(UserRole.PetOwner), UserRole.PetOwner);
        using var s = _f.NewScope();
        var profile = (await _f.Get<IClinicDirectoryService>(s).GetProfileAsync(id)).Value!;
        Assert.Null(profile.Email);
        Assert.Empty(profile.Hours);
        Assert.Empty(profile.Services);
        Assert.Empty(profile.Professionals);
    }

    [Fact]
    public async Task Perfil_inexistente_o_suspendido_es_NotFound_para_el_dueno()
    {
        var suspended = await SeedClinicAsync("Suspendida", status: ClinicStatus.Suspended);
        _f.CurrentUser.As(await _f.SeedUserAsync(UserRole.PetOwner), UserRole.PetOwner);
        using var s = _f.NewScope();
        var svc = _f.Get<IClinicDirectoryService>(s);
        Assert.Equal(ErrorType.NotFound, (await svc.GetProfileAsync(Guid.NewGuid())).ErrorType);
        Assert.Equal(ErrorType.NotFound, (await svc.GetProfileAsync(suspended)).ErrorType);
    }

    [Fact]
    public async Task Veterinario_no_puede_agendar_desde_el_perfil()
    {
        var (clinic, _, vet) = await SeedFullClinicAsync();
        _f.CurrentUser.As(vet, UserRole.AttendingVet);
        using var s = _f.NewScope();
        Assert.False((await _f.Get<IClinicDirectoryService>(s).GetProfileAsync(clinic)).Value!.CanBook);
    }

    [Fact]
    public async Task Admin_de_otra_clinica_no_puede_editar_y_nada_cambia()
    {
        var (clinic, _, _) = await SeedFullClinicAsync();
        var otherClinic = await SeedClinicAsync("Otra");
        var otherAdmin = await _f.SeedUserAsync(UserRole.ClinicAdmin, orgId: otherClinic);
        var result = await UpdateAs(otherAdmin, UserRole.ClinicAdmin, Profile(clinic));
        Assert.False(result.Success);
        Assert.Contains(result.ErrorType, new[] { ErrorType.Forbidden, ErrorType.NotFound });
        using var s = _f.NewScope();
        Assert.False(await _f.Get<AppDbContext>(s).ClinicServiceOfferings.AnyAsync(x => x.ClinicId == clinic));
    }

    [Fact]
    public async Task Dueno_y_veterinario_no_pueden_editar()
    {
        var (clinic, _, vet) = await SeedFullClinicAsync();
        Assert.False((await UpdateAs(vet, UserRole.AttendingVet, Profile(clinic))).Success);
        Assert.False((await UpdateAs(await _f.SeedUserAsync(UserRole.PetOwner), UserRole.PetOwner, Profile(clinic))).Success);
    }

    [Theory]
    [InlineData("no-es-correo", 8, 17, 1)]
    [InlineData("ok@clinica.cr", 17, 8, 1)]
    [InlineData("ok@clinica.cr", 8, 17, 999)]
    public async Task Datos_invalidos_son_Validation(string email, int opens, int closes, int service)
    {
        var (clinic, admin, _) = await SeedFullClinicAsync();
        var result = await UpdateAs(admin, UserRole.ClinicAdmin, Profile(clinic, email,
            new[] { new OpeningHoursDto(DayOfWeek.Monday, new(opens, 0), new(closes, 0)) }, new[] { (VetServiceType)service }));
        Assert.Equal(ErrorType.Validation, result.ErrorType);
    }

    [Fact]
    public async Task Dia_repetido_es_Validation()
    {
        var (clinic, admin, _) = await SeedFullClinicAsync();
        var monday = new OpeningHoursDto(DayOfWeek.Monday, new(8, 0), new(12, 0));
        Assert.Equal(ErrorType.Validation, (await UpdateAs(admin, UserRole.ClinicAdmin, Profile(clinic, hours: new[] { monday, monday }))).ErrorType);
    }
}
