using Microsoft.EntityFrameworkCore;
using VetPlatform.Application.Common;
using VetPlatform.Application.Features.Audit;
using VetPlatform.Application.Features.Reports;
using VetPlatform.Domain.Entities.Audit;
using VetPlatform.Domain.Entities.Clinical;
using VetPlatform.Domain.Entities.Scheduling;
using VetPlatform.Domain.Enums;
using VetPlatform.Infrastructure.Data;

namespace VetPlatform.Infrastructure.Services;

public class ReportService(AppDbContext db, ICurrentUserService user, IAuditService audit) : IReportService
{
    private static readonly TimeSpan CostaRicaOffset = TimeSpan.FromHours(-6);

    private bool IsAdmin => user.UserId.HasValue && user.IsInRole(UserRole.PlatformAdmin);

    public async Task<Result<ReportFilterOptionsDto>> GetFilterOptionsAsync(CancellationToken ct = default)
    {
        if (!IsAdmin) return Result<ReportFilterOptionsDto>.Forbidden();
        var vets = await db.Users.AsNoTracking()
            .Where(u => db.Consultations.Any(c => c.VetUserId == u.Id && c.Status == ConsultationStatus.Confirmed) ||
                        db.EmergencyAttendances.Any(e => e.VetUserId == u.Id))
            .OrderBy(u => u.FullName).Select(u => new VetOptionDto(u.Id, u.FullName)).ToListAsync(ct);
        var species = await db.Pets.AsNoTracking().Select(p => p.Species).Distinct().OrderBy(s => s).ToListAsync(ct);
        return Result<ReportFilterOptionsDto>.Ok(new ReportFilterOptionsDto(vets, species));
    }

    public async Task<Result<IReadOnlyList<AttentionRowDto>>> GetAttentionsAsync(AttentionReportQuery q, CancellationToken ct = default)
    {
        if (!IsAdmin)
        {
            // MVC turns Forbid into a 302, which AuditMiddleware never sees, so the denial is logged here.
            if (user.UserId is { } denied)
                await audit.LogAsync(denied, AuditAction.AccessDenied, "AttentionReport", "*", null, AuditLog.Results.Denied, null, ct);
            return Result<IReadOnlyList<AttentionRowDto>>.Forbidden();
        }
        if (q.From > q.To) return Result<IReadOnlyList<AttentionRowDto>>.Invalid("La fecha inicial no puede ser posterior a la fecha final.");
        var from = new DateTimeOffset(q.From.ToDateTime(TimeOnly.MinValue), CostaRicaOffset);
        var to = new DateTimeOffset(q.To.AddDays(1).ToDateTime(TimeOnly.MinValue), CostaRicaOffset);

        var consultations = from c in db.Consultations.AsNoTracking()
                            join r in db.ClinicalRecords on c.ClinicalRecordId equals r.Id
                            join p in db.Pets on r.PetId equals p.Id
                            join v in db.Users on c.VetUserId equals v.Id
                            where c.Status == ConsultationStatus.Confirmed
                            select new AttentionRow { Id = c.Id, AttendanceDate = c.AttendanceDate, Pet = p.Name, Species = p.Species, VetUserId = c.VetUserId, Vet = v.FullName, SourceType = c.SourceType };
        // The emergency flow stores its attendances separately, never as a Consultation.
        var emergencies = from e in db.EmergencyAttendances.AsNoTracking()
                          join r in db.ClinicalRecords on e.ClinicalRecordId equals r.Id
                          join p in db.Pets on r.PetId equals p.Id
                          join v in db.Users on e.VetUserId equals v.Id
                          select new AttentionRow { Id = e.Id, AttendanceDate = e.AttendanceDate, Pet = p.Name, Species = p.Species, VetUserId = e.VetUserId, Vet = v.FullName, SourceType = Consultation.SourceTypes.Emergency };

        var rows = (await Filter(consultations, q, from, to).ToListAsync(ct))
            .Concat(await Filter(emergencies, q, from, to).ToListAsync(ct))
            .Where(x => x.AttendanceDate >= from && x.AttendanceDate < to)
            .OrderBy(x => x.AttendanceDate).ThenBy(x => x.Id)
            .Select(x => new AttentionRowDto(x.Id, x.AttendanceDate.ToOffset(CostaRicaOffset), x.Pet, x.Species, x.Vet, x.SourceType))
            .ToList();
        // Bulk read of patient data: metadata only (filters and row count), never clinical content.
        await audit.LogAsync(user.UserId!.Value, AuditAction.Read, "AttentionReport", "*", null, AuditLog.Results.Allowed,
            $"from={q.From:yyyy-MM-dd};to={q.To:yyyy-MM-dd};vet={q.VetUserId};species={q.Species?.Trim()};rows={rows.Count}", ct);
        return Result<IReadOnlyList<AttentionRowDto>>.Ok(rows);
    }

    // Initializer-style (not positional) so EF can translate filters applied after the projection.
    private sealed class AttentionRow
    {
        public Guid Id { get; init; }
        public DateTimeOffset AttendanceDate { get; init; }
        public string Pet { get; init; } = "";
        public string Species { get; init; } = "";
        public Guid VetUserId { get; init; }
        public string Vet { get; init; } = "";
        public string SourceType { get; init; } = "";
    }

    private IQueryable<AttentionRow> Filter(IQueryable<AttentionRow> query, AttentionReportQuery q, DateTimeOffset from, DateTimeOffset to)
    {
        if (q.VetUserId is { } vetId) query = query.Where(x => x.VetUserId == vetId);
        if (!string.IsNullOrWhiteSpace(q.Species)) { var species = q.Species.Trim(); query = query.Where(x => x.Species == species); }
        // SQLite (tests) cannot translate DateTimeOffset comparisons; the caller's in-memory filter covers it.
        if (db.Database.ProviderName != "Microsoft.EntityFrameworkCore.Sqlite")
            query = query.Where(x => x.AttendanceDate >= from && x.AttendanceDate < to);
        return query;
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
