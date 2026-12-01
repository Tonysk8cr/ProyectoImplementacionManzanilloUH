using FluentAssertions;
using VetPlatform.Application.Common;
using VetPlatform.Application.Features.Reports;
using VetPlatform.Domain.Entities.Clinical;
using VetPlatform.Domain.Entities.Identity;
using VetPlatform.Domain.Entities.Scheduling;
using VetPlatform.Domain.Enums;
using VetPlatform.Infrastructure.Data;
using Xunit;

namespace VetPlatform.Application.Tests;

/// <summary>T19 (#105): PBI #59 reporte de atenciones y PBI #60 tablero de indicadores.</summary>
public class T19ReportServiceTests : IDisposable
{
    private readonly TestFixture _f = new();
    private static readonly TimeSpan Cr = TimeSpan.FromHours(-6);
    public void Dispose() => _f.Dispose();

    private async Task<Guid> Admin() { var id = await _f.SeedUserAsync(UserRole.PlatformAdmin); _f.CurrentUser.As(id, UserRole.PlatformAdmin); return id; }

    private async Task<(Guid DraVet, Guid DrVet)> SeedAttentions()
    {
        using var s = _f.NewScope();
        var db = _f.Get<AppDbContext>(s);
        var owner = new User { Email = $"{Guid.NewGuid():N}@t.com", FullName = "Dueño", PasswordHash = "x" };
        var dra = new User { Email = $"{Guid.NewGuid():N}@t.com", FullName = "Dra. Solís", PasswordHash = "x" };
        var dr = new User { Email = $"{Guid.NewGuid():N}@t.com", FullName = "Dr. Mora", PasswordHash = "x" };
        var dog = new Pet { OwnerId = owner.Id, Name = "Firulais", Species = "Perro", QrCode = Pet.GenerateOpaqueQrCode() };
        var cat = new Pet { OwnerId = owner.Id, Name = "Michi", Species = "Gato", QrCode = Pet.GenerateOpaqueQrCode() };
        var dogRecord = new ClinicalRecord { PetId = dog.Id };
        var catRecord = new ClinicalRecord { PetId = cat.Id };
        db.Users.AddRange(owner, dra, dr); db.Pets.AddRange(dog, cat); db.ClinicalRecords.AddRange(dogRecord, catRecord);
        Consultation C(ClinicalRecord r, User v, DateTimeOffset at, ConsultationStatus st = ConsultationStatus.Confirmed, string src = Consultation.SourceTypes.Routine) =>
            new() { ClinicalRecordId = r.Id, VetUserId = v.Id, AttendanceDate = at, RegistrationDate = at, Notes = "n", Status = st, SourceType = src };
        db.Consultations.AddRange(
            C(dogRecord, dra, new DateTimeOffset(2026, 10, 1, 9, 0, 0, Cr)),
            // 23:30 local on Oct 10 = next UTC day; must still count as Oct 10.
            C(catRecord, dr, new DateTimeOffset(2026, 10, 11, 5, 30, 0, TimeSpan.Zero), src: Consultation.SourceTypes.Emergency),
            C(dogRecord, dr, new DateTimeOffset(2026, 10, 20, 9, 0, 0, Cr)),
            C(dogRecord, dra, new DateTimeOffset(2026, 10, 15, 9, 0, 0, Cr), ConsultationStatus.Draft),
            C(catRecord, dra, new DateTimeOffset(2026, 11, 2, 9, 0, 0, Cr)));
        await db.SaveChangesAsync();
        return (dra.Id, dr.Id);
    }

    private async Task<Result<IReadOnlyList<AttentionRowDto>>> Report(AttentionReportQuery q)
    {
        using var s = _f.NewScope();
        return await _f.Get<IReportService>(s).GetAttentionsAsync(q);
    }

    [Fact] // CA01
    public async Task Admin_gets_confirmed_attentions_inside_the_local_period_in_date_order()
    {
        await SeedAttentions(); await Admin();
        var result = await Report(new(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)));
        result.Success.Should().BeTrue();
        result.Value!.Select(r => r.Pet).Should().Equal("Firulais", "Michi", "Firulais"); // Draft and November excluded
        result.Value![1].AttendanceDate.Should().Be(new DateTimeOffset(2026, 10, 10, 23, 30, 0, Cr));
        result.Value![1].SourceType.Should().Be(Consultation.SourceTypes.Emergency);
        (await Report(new(new DateOnly(2026, 10, 10), new DateOnly(2026, 10, 10)))).Value.Should().ContainSingle(r => r.Pet == "Michi");
    }

    [Fact] // CA01 + CA02: real emergency flow stores EmergencyAttendances, not Consultations
    public async Task Report_includes_attendances_registered_through_the_real_emergency_flow()
    {
        var s = await ClinicalScenario.CreateAsync(_f);
        var er = await _f.SeedUserAsync(UserRole.EmergencyVet);
        var access = await _f.RunAs<VetPlatform.Application.Features.Emergency.IEmergencyService, Result<VetPlatform.Application.Features.Emergency.EmergencyAccessDto>>(er, new[] { UserRole.EmergencyVet },
            svc => svc.RequestAccessAsync(new(s.PetId, er, "Atropellamiento, requiere historial")));
        var localAt = new DateTimeOffset(2026, 10, 25, 22, 0, 0, Cr);
        (await _f.RunAs<VetPlatform.Application.Features.Emergency.IEmergencyService, Result<VetPlatform.Application.Features.Emergency.EmergencyAttendanceDto>>(er, new[] { UserRole.EmergencyVet },
            svc => svc.RegisterAttendanceAsync(new(access.Value!.Id, localAt, "Fractura", "Inmovilización", null)))).Success.Should().BeTrue();
        await Admin();

        var oct = await Report(new(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)));
        var row = oct.Value.Should().ContainSingle().Subject;
        row.SourceType.Should().Be(Consultation.SourceTypes.Emergency);
        row.Pet.Should().Be("Firulais"); row.Species.Should().Be("Perro"); row.AttendanceDate.Should().Be(localAt);
        (await Report(new(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), VetUserId: er))).Value.Should().ContainSingle();
        (await Report(new(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), VetUserId: s.VetId))).Value.Should().BeEmpty();
        (await Report(new(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), Species: "Gato"))).Value.Should().BeEmpty();
        (await Report(new(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)))).Value.Should().BeEmpty();
        using var scope = _f.NewScope();
        (await _f.Get<IReportService>(scope).GetFilterOptionsAsync()).Value!.Vets.Should().ContainSingle(v => v.Id == er);
    }

    [Fact] // CA02
    public async Task Filters_by_vet_and_species_return_only_matching_rows()
    {
        var (dra, dr) = await SeedAttentions(); await Admin();
        var oct = (From: new DateOnly(2026, 10, 1), To: new DateOnly(2026, 10, 31));
        (await Report(new(oct.From, oct.To, VetUserId: dra))).Value.Should().ContainSingle().Which.Vet.Should().Be("Dra. Solís");
        (await Report(new(oct.From, oct.To, Species: "Gato"))).Value.Should().ContainSingle().Which.Pet.Should().Be("Michi");
        (await Report(new(oct.From, oct.To, dr, "Perro"))).Value.Should().ContainSingle().Which.AttendanceDate.Day.Should().Be(20);
        (await Report(new(oct.From, oct.To, dra, "Gato"))).Value.Should().BeEmpty();
    }

    [Fact] // CA02 filter options
    public async Task Filter_options_list_vets_with_attentions_and_existing_species()
    {
        await SeedAttentions(); await Admin();
        using var s = _f.NewScope();
        var options = (await _f.Get<IReportService>(s).GetFilterOptionsAsync()).Value!;
        options.Vets.Select(v => v.Name).Should().Equal("Dr. Mora", "Dra. Solís");
        options.Species.Should().Equal("Gato", "Perro");
    }

    [Fact] // CA03
    public async Task Period_without_attentions_returns_empty_list_and_inverted_period_is_rejected()
    {
        await SeedAttentions(); await Admin();
        (await Report(new(new DateOnly(2025, 1, 1), new DateOnly(2025, 1, 31)))).Value.Should().BeEmpty();
        var inverted = await Report(new(new DateOnly(2026, 10, 31), new DateOnly(2026, 10, 1)));
        inverted.ErrorType.Should().Be(ErrorType.Validation);
    }

    [Fact] // CA04
    public void Csv_contains_the_same_rows_escapes_commas_and_neutralizes_formulas()
    {
        var rows = new[]
        {
            new AttentionRowDto(Guid.NewGuid(), new DateTimeOffset(2026, 10, 10, 23, 30, 0, Cr), "Luna, la gata", "Gato", "Dr. \"Pepe\"", "Emergency"),
            new AttentionRowDto(Guid.NewGuid(), new DateTimeOffset(2026, 10, 11, 8, 0, 0, Cr), "=HYPERLINK(\"x\")", "Perro", "Dra. Solís", "Routine"),
        };
        var lines = AttentionReportCsv.Build(rows).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        lines.Should().Equal(
            "Fecha,Mascota,Especie,Veterinario,Tipo",
            "10/10/2026 23:30,\"Luna, la gata\",Gato,\"Dr. \"\"Pepe\"\"\",Emergencia",
            "11/10/2026 08:00,\"'=HYPERLINK(\"\"x\"\")\",Perro,Dra. Solís,Rutina");
    }

    [Theory] // CA05 / #60 CA04
    [InlineData(UserRole.ClinicAdmin)]
    [InlineData(UserRole.AttendingVet)]
    [InlineData(UserRole.PetOwner)]
    public async Task Non_platform_admins_are_forbidden(UserRole role)
    {
        await SeedAttentions();
        _f.CurrentUser.As(await _f.SeedUserAsync(role), role);
        using var s = _f.NewScope();
        var svc = _f.Get<IReportService>(s);
        (await svc.GetAttentionsAsync(new(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)))).ErrorType.Should().Be(ErrorType.Forbidden);
        (await svc.GetFilterOptionsAsync()).ErrorType.Should().Be(ErrorType.Forbidden);
        (await svc.GetDashboardAsync()).ErrorType.Should().Be(ErrorType.Forbidden);
    }

    [Fact] // security: bulk reads and denials leave an audit trail without clinical content
    public async Task Report_reads_and_denials_are_audited_with_metadata_only()
    {
        await SeedAttentions();
        var admin = await Admin();
        await Report(new(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), Species: "Perro"));
        var clinicAdmin = await _f.SeedUserAsync(UserRole.ClinicAdmin);
        _f.CurrentUser.As(clinicAdmin, UserRole.ClinicAdmin);
        await Report(new(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)));

        using var s = _f.NewScope();
        var logs = _f.Get<AppDbContext>(s).AuditLogs.Where(a => a.ResourceType == "AttentionReport").ToList();
        logs.Should().ContainSingle(a => a.ActorUserId == admin && a.Action == AuditAction.Read && a.Context!.Contains("species=Perro") && a.Context.Contains("rows=2"));
        logs.Should().ContainSingle(a => a.ActorUserId == clinicAdmin && a.Action == AuditAction.AccessDenied);
        logs.Should().NotContain(a => a.Context != null && a.Context.Contains("Firulais"));
    }

    [Fact] // #60 CA03
    public async Task Dashboard_shows_zero_when_there_is_no_data()
    {
        await Admin();
        using var s = _f.NewScope();
        (await _f.Get<IReportService>(s).GetDashboardAsync()).Value.Should().Be(new DashboardDto(0, 0, 0));
    }

    [Fact] // #60 CA01 + CA02
    public async Task Dashboard_counts_real_data_and_reflects_changes_on_reload()
    {
        await Admin();
        Guid booked;
        using (var s = _f.NewScope())
        {
            var db = _f.Get<AppDbContext>(s);
            var owner = new User { Email = $"{Guid.NewGuid():N}@t.com", FullName = "Dueño", PasswordHash = "x" };
            db.Users.Add(owner);
            db.Pets.AddRange(
                new Pet { OwnerId = owner.Id, Name = "A", Species = "Perro", QrCode = Pet.GenerateOpaqueQrCode() },
                new Pet { OwnerId = owner.Id, Name = "B", Species = "Gato", QrCode = Pet.GenerateOpaqueQrCode() },
                new Pet { OwnerId = owner.Id, Name = "C", Species = "Gato", Status = PetStatus.Inactive, QrCode = Pet.GenerateOpaqueQrCode() });
            Appointment A(string status) => new() { OwnerId = owner.Id, PetId = Guid.NewGuid(), ClinicId = Guid.NewGuid(), VetUserId = Guid.NewGuid(), SlotId = Guid.NewGuid(), Status = status };
            var pending = A(Appointment.Statuses.Booked);
            booked = pending.Id;
            db.Appointments.AddRange(pending, A(Appointment.Statuses.Booked), A(Appointment.Statuses.Completed),
                A(Appointment.Statuses.Cancelled), A(Appointment.Statuses.NoShow));
            await db.SaveChangesAsync();
        }
        using (var s = _f.NewScope())
            (await _f.Get<IReportService>(s).GetDashboardAsync()).Value.Should().Be(new DashboardDto(1, 2, 2));
        using (var s = _f.NewScope())
        {
            var db = _f.Get<AppDbContext>(s);
            db.Appointments.Single(a => a.Id == booked).Status = Appointment.Statuses.Completed;
            await db.SaveChangesAsync();
        }
        using (var s = _f.NewScope())
            (await _f.Get<IReportService>(s).GetDashboardAsync()).Value.Should().Be(new DashboardDto(2, 1, 2));
    }
}
