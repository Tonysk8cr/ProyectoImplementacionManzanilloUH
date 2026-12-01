using Microsoft.EntityFrameworkCore;
using VetPlatform.Application.Common;
using VetPlatform.Application.Features.Reports;
using VetPlatform.Domain.Entities.Scheduling;
using VetPlatform.Domain.Enums;
using VetPlatform.Infrastructure.Data;

namespace VetPlatform.Infrastructure.Services;

public class ReportService(AppDbContext db, ICurrentUserService user) : IReportService
{
    private static readonly TimeSpan CostaRicaOffset = TimeSpan.FromHours(-6);

    private bool IsAdmin => user.UserId.HasValue && user.IsInRole(UserRole.PlatformAdmin);

    public async Task<Result<ReportFilterOptionsDto>> GetFilterOptionsAsync(CancellationToken ct = default)
    {
        if (!IsAdmin) return Result<ReportFilterOptionsDto>.Forbidden();
        var vets = await db.Users.AsNoTracking()
            .Where(u => db.Consultations.Any(c => c.VetUserId == u.Id && c.Status == ConsultationStatus.Confirmed))
            .OrderBy(u => u.FullName).Select(u => new VetOptionDto(u.Id, u.FullName)).ToListAsync(ct);
        var species = await db.Pets.AsNoTracking().Select(p => p.Species).Distinct().OrderBy(s => s).ToListAsync(ct);
        return Result<ReportFilterOptionsDto>.Ok(new ReportFilterOptionsDto(vets, species));
    }

    public async Task<Result<IReadOnlyList<AttentionRowDto>>> GetAttentionsAsync(AttentionReportQuery q, CancellationToken ct = default)
    {
        if (!IsAdmin) return Result<IReadOnlyList<AttentionRowDto>>.Forbidden();
        if (q.From > q.To) return Result<IReadOnlyList<AttentionRowDto>>.Invalid("La fecha inicial no puede ser posterior a la fecha final.");
        var from = new DateTimeOffset(q.From.ToDateTime(TimeOnly.MinValue), CostaRicaOffset);
        var to = new DateTimeOffset(q.To.AddDays(1).ToDateTime(TimeOnly.MinValue), CostaRicaOffset);

        var query = from c in db.Consultations.AsNoTracking()
                    join r in db.ClinicalRecords on c.ClinicalRecordId equals r.Id
                    join p in db.Pets on r.PetId equals p.Id
                    join v in db.Users on c.VetUserId equals v.Id
                    where c.Status == ConsultationStatus.Confirmed
                    select new { c.Id, c.AttendanceDate, Pet = p.Name, p.Species, c.VetUserId, Vet = v.FullName, c.SourceType };
        if (q.VetUserId is { } vetId) query = query.Where(x => x.VetUserId == vetId);
        if (!string.IsNullOrWhiteSpace(q.Species)) { var species = q.Species.Trim(); query = query.Where(x => x.Species == species); }
        // SQLite (tests) cannot translate DateTimeOffset comparisons; the in-memory filter below covers it.
        if (db.Database.ProviderName != "Microsoft.EntityFrameworkCore.Sqlite")
            query = query.Where(x => x.AttendanceDate >= from && x.AttendanceDate < to);

        var rows = (await query.ToListAsync(ct))
            .Where(x => x.AttendanceDate >= from && x.AttendanceDate < to)
            .OrderBy(x => x.AttendanceDate).ThenBy(x => x.Id)
            .Select(x => new AttentionRowDto(x.Id, x.AttendanceDate.ToOffset(CostaRicaOffset), x.Pet, x.Species, x.Vet, x.SourceType))
            .ToList();
        return Result<IReadOnlyList<AttentionRowDto>>.Ok(rows);
    }

    public async Task<Result<DashboardDto>> GetDashboardAsync(CancellationToken ct = default)
    {
        if (!IsAdmin) return Result<DashboardDto>.Forbidden();
        var completed = await db.Appointments.CountAsync(a => a.Status == Appointment.Statuses.Completed, ct);
        var pending = await db.Appointments.CountAsync(a => a.Status == Appointment.Statuses.Booked, ct);
        var activePets = await db.Pets.CountAsync(p => p.Status == PetStatus.Active, ct);
        return Result<DashboardDto>.Ok(new DashboardDto(completed, pending, activePets));
    }
}
