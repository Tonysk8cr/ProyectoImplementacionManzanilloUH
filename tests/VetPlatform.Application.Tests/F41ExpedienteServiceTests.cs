using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using VetPlatform.Application.Common;
using VetPlatform.Application.Features.Clinical;
using VetPlatform.Application.Features.Organizations;
using VetPlatform.Domain.Entities.Audit;
using VetPlatform.Domain.Entities.Identity;
using VetPlatform.Domain.Entities.Organizations;
using VetPlatform.Domain.Enums;
using VetPlatform.Infrastructure.Data;
using Xunit;

namespace VetPlatform.Application.Tests;

/// <summary>
/// F41 / PBI #109 (tasks #43, #44, #45): el personal veterinario registra un expediente único por mascota,
/// asociado a un dueño, con validación de obligatorios y de duplicados.
/// </summary>
public class F41ExpedienteServiceTests : IDisposable
{
    private readonly TestFixture _f = new();
    public void Dispose() => _f.Dispose();
    private static readonly UserRole[] Vet = { UserRole.AttendingVet };

    private Guid _vet, _owner;
    private string _ownerEmail = "", _ownerCedula = "";

    /// <summary>Veterinario integrante de una clínica activa + dueño con perfil (cédula).</summary>
    private async Task SeedAsync()
    {
        var s = await ClinicalScenario.CreateAsync(_f, assignVet: false);
        _vet = s.VetId;
        _owner = await _f.SeedUserAsync(UserRole.PetOwner);
        _ownerCedula = "1" + Random.Shared.Next(10_000_000, 99_999_999);
        using var scope = _f.NewScope();
        var db = _f.Get<AppDbContext>(scope);
        _ownerEmail = (await db.Users.SingleAsync(u => u.Id == _owner)).Email;
        db.OwnerProfiles.Add(new OwnerProfile { UserId = _owner, IdentificationNumber = _ownerCedula, Phone = "88887777", CreatedAt = _f.Clock.Now, UpdatedAt = _f.Clock.Now });
        await db.SaveChangesAsync();
    }

    private Task<Result<PetDto>> RegistrarAsync(Guid actor, string lookup, string name = "Luna", string species = "Gato",
        bool consent = true, UserRole[]? roles = null) =>
        _f.RunAs<IClinicalService, Result<PetDto>>(actor, roles ?? Vet, svc =>
            svc.RegisterClinicalRecordAsync(new RegisterClinicalRecordCommand(lookup, name, species, "Siamés", new DateOnly(2023, 1, 10), consent)));

    private async Task<T> DbAsync<T>(Func<AppDbContext, Task<T>> q)
    {
        using var scope = _f.NewScope();
        return await q(_f.Get<AppDbContext>(scope));
    }

    [Fact]
    public async Task CA01_CA02_crea_mascota_y_un_unico_expediente_asociado_al_dueno_por_cedula()
    {
        await SeedAsync();

        var r = await RegistrarAsync(_vet, _ownerCedula);

        r.Success.Should().BeTrue(string.Join(",", r.Errors));
        r.Value!.OwnerId.Should().Be(_owner);
        (await DbAsync(db => db.ClinicalRecords.CountAsync(c => c.PetId == r.Value.Id))).Should().Be(1);
        // El dueño ve la mascota en su lista.
        var mine = await _f.RunAs<IClinicalService, Result<IReadOnlyList<PetDto>>>(_owner, new[] { UserRole.PetOwner }, s => s.GetMyPetsAsync());
        mine.Value!.Select(p => p.Id).Should().Contain(r.Value.Id);
    }

    [Fact]
    public async Task El_dueno_tambien_se_encuentra_por_correo_sin_importar_mayusculas()
    {
        await SeedAsync();

        var r = await RegistrarAsync(_vet, "  " + _ownerEmail.ToUpperInvariant() + " ");

        r.Success.Should().BeTrue(string.Join(",", r.Errors));
        r.Value!.OwnerId.Should().Be(_owner);
    }

    [Fact]
    public async Task El_veterinario_queda_como_regente_puede_ver_el_expediente_y_se_notifica_al_dueno()
    {
        await SeedAsync();

        var r = await RegistrarAsync(_vet, _ownerCedula);

        var history = await _f.RunAs<IClinicalService, Result<ClinicalRecordDto>>(_vet, Vet, s => s.GetHistoryAsync(r.Value!.Id));
        history.Success.Should().BeTrue();
        (await DbAsync(db => db.AttendingVetRelationships.CountAsync(x => x.PetId == r.Value!.Id && x.VetUserId == _vet && x.IsActive))).Should().Be(1);
        (await DbAsync(db => db.Notifications.CountAsync(n => n.RecipientUserId == _owner && n.RelatedEntityId == r.Value!.Id))).Should().Be(1);
        (await DbAsync(db => db.AuditLogs.CountAsync(a => a.ActorUserId == _vet && a.ResourceType == "ClinicalRecord" && a.Action == AuditAction.Create))).Should().Be(1);
        // El dueño conserva el control: puede revocar la regencia.
        var revoke = await _f.RunAs<IVetRelationshipService, Result<bool>>(_owner, new[] { UserRole.PetOwner }, s => s.RevokeAsync(new RevokeAttendingVetCommand(r.Value!.Id)));
        revoke.Success.Should().BeTrue();
    }

    [Theory]
    [InlineData("", "Luna", "Gato")]
    [InlineData("   ", "Luna", "Gato")]
    [InlineData("CEDULA", "", "Gato")]
    [InlineData("CEDULA", "Luna", "")]
    public async Task CA03_rechaza_si_falta_dueno_nombre_o_especie(string lookup, string name, string species)
    {
        await SeedAsync();

        var r = await RegistrarAsync(_vet, lookup == "CEDULA" ? _ownerCedula : lookup, name, species);

        r.Success.Should().BeFalse();
        r.ErrorType.Should().Be(ErrorType.Validation);
        (await DbAsync(db => db.Pets.CountAsync())).Should().Be(1); // solo la mascota del escenario
    }

    [Fact]
    public async Task CA02_no_se_guarda_si_el_dueno_no_existe_o_no_es_tutor()
    {
        await SeedAsync();

        (await RegistrarAsync(_vet, "999999999")).ErrorType.Should().Be(ErrorType.Validation);
        (await RegistrarAsync(_vet, "nadie@test.com")).ErrorType.Should().Be(ErrorType.Validation);
        var otherVetEmail = await DbAsync(db => db.Users.Where(u => u.Id == _vet).Select(u => u.Email).SingleAsync());
        (await RegistrarAsync(_vet, otherVetEmail)).ErrorType.Should().Be(ErrorType.Validation);
        (await DbAsync(db => db.Pets.CountAsync())).Should().Be(1);
        // Búsquedas fallidas quedan auditadas sin guardar la cédula/correo consultado.
        var audits = await DbAsync(db => db.AuditLogs.Where(a => a.ResourceType == "OwnerLookup" && a.ActorUserId == _vet).ToListAsync());
        audits.Should().HaveCount(3).And.OnlyContain(a => a.Result == AuditLog.Results.Denied && a.Context == "owner-not-found");
    }

    [Fact]
    public async Task CA02_no_se_asocia_a_un_dueno_suspendido()
    {
        await SeedAsync();
        await DbAsync(async db => { (await db.Users.SingleAsync(u => u.Id == _owner)).IsSuspended = true; return await db.SaveChangesAsync(); });

        (await RegistrarAsync(_vet, _ownerCedula)).ErrorType.Should().Be(ErrorType.Validation);
    }

    [Fact]
    public async Task Se_exige_la_autorizacion_del_dueno()
    {
        await SeedAsync();

        var r = await RegistrarAsync(_vet, _ownerCedula, consent: false);

        r.ErrorType.Should().Be(ErrorType.Validation);
        r.Errors.Should().Contain(e => e.Contains("autoriza"));
    }

    [Fact]
    public async Task CA04_T45_no_permite_un_segundo_expediente_para_la_misma_mascota()
    {
        await SeedAsync();
        (await RegistrarAsync(_vet, _ownerCedula, "Luna", "Gato")).Success.Should().BeTrue();

        var dup = await RegistrarAsync(_vet, _ownerEmail, "  luna ", "GATO");

        dup.ErrorType.Should().Be(ErrorType.Conflict);
        (await DbAsync(db => db.Pets.CountAsync(p => p.OwnerId == _owner))).Should().Be(1);
        (await DbAsync(db => db.ClinicalRecords.CountAsync())).Should().Be(2); // escenario + Luna
    }

    [Fact]
    public async Task T45_mismo_nombre_con_otra_especie_u_otro_dueno_no_es_duplicado()
    {
        await SeedAsync();
        (await RegistrarAsync(_vet, _ownerCedula, "Luna", "Gato")).Success.Should().BeTrue();

        (await RegistrarAsync(_vet, _ownerCedula, "Luna", "Perro")).Success.Should().BeTrue();
        var otherOwnerEmail = await DbAsync(db => db.Users.Where(u => u.Id != _owner && u.UserRoles.Any(r => r.Role == UserRole.PetOwner)).Select(u => u.Email).FirstAsync());
        (await RegistrarAsync(_vet, otherOwnerEmail, "Luna", "Gato")).Success.Should().BeTrue();
    }

    [Fact]
    public async Task T45_el_alta_del_tutor_tambien_rechaza_duplicados()
    {
        await SeedAsync();
        (await RegistrarAsync(_vet, _ownerCedula, "Luna", "Gato")).Success.Should().BeTrue();

        var dup = await _f.RunAs<IClinicalService, Result<PetDto>>(_owner, new[] { UserRole.PetOwner },
            s => s.CreatePetAsync(new CreatePetCommand(_owner, "LUNA", "gato", null, null)));

        dup.ErrorType.Should().Be(ErrorType.Conflict);
    }

    [Fact]
    public async Task CA05_un_tutor_no_puede_crear_expedientes_y_queda_auditado()
    {
        await SeedAsync();

        var r = await RegistrarAsync(_owner, _ownerCedula, roles: new[] { UserRole.PetOwner });

        r.ErrorType.Should().Be(ErrorType.Forbidden);
        (await DbAsync(db => db.AuditLogs.CountAsync(a => a.ActorUserId == _owner && a.Result == AuditLog.Results.Denied))).Should().Be(1);
    }

    [Fact]
    public async Task CA05_veterinario_sin_clinica_activa_no_esta_autorizado()
    {
        await SeedAsync();
        var lonelyVet = await _f.SeedUserAsync(UserRole.AttendingVet);

        (await RegistrarAsync(lonelyVet, _ownerCedula)).ErrorType.Should().Be(ErrorType.Forbidden);

        await DbAsync(async db =>
        {
            (await db.Clinics.SingleAsync()).Status = ClinicStatus.Suspended;
            return await db.SaveChangesAsync();
        });
        (await RegistrarAsync(_vet, _ownerCedula)).ErrorType.Should().Be(ErrorType.Forbidden);
    }

    [Fact]
    public async Task CA05_veterinario_no_verificado_o_suspendido_no_esta_autorizado()
    {
        await SeedAsync();
        await DbAsync(async db => { (await db.Users.SingleAsync(u => u.Id == _vet)).IsSuspended = true; return await db.SaveChangesAsync(); });

        (await RegistrarAsync(_vet, _ownerCedula)).ErrorType.Should().Be(ErrorType.Forbidden);
    }
}
