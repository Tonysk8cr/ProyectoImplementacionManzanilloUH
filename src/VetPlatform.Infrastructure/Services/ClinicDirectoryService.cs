using System.Net.Mail;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using VetPlatform.Application.Common;
using VetPlatform.Application.Features.Audit;
using VetPlatform.Application.Features.Organizations;
using VetPlatform.Application.Features.Scheduling;
using VetPlatform.Domain.Common;
using VetPlatform.Domain.Entities.Audit;
using VetPlatform.Domain.Entities.Organizations;
using VetPlatform.Domain.Enums;
using VetPlatform.Infrastructure.Data;

namespace VetPlatform.Infrastructure.Services;

public class ClinicDirectoryService(AppDbContext db, ICurrentUserService user, IClinicAppointmentService appointments, IAuditService audit, TimeProvider time) : IClinicDirectoryService
{
    private static readonly Regex PhonePattern = new(@"^[0-9 +()\-]{7,30}$", RegexOptions.Compiled);

    private bool IsStaff => user.IsInRole(UserRole.PlatformAdmin) || user.IsInRole(UserRole.ClinicAdmin) ||
        user.IsInRole(UserRole.AttendingVet) || user.IsInRole(UserRole.EmergencyVet) || user.IsInRole(UserRole.ExternalVet);

    private async Task<IQueryable<Clinic>> VisibleAsync(CancellationToken ct)
    {
        var query = db.Clinics.AsNoTracking();
        if (IsStaff)
        {
            var allowed = await appointments.GetClinicsAsync(ct);
            var ids = allowed.Value?.Select(c => c.Id).ToArray() ?? Array.Empty<Guid>();
            return query.Where(c => ids.Contains(c.Id));
        }
        return query.Where(c => c.Status == ClinicStatus.Active);
    }

    private async Task<IReadOnlyList<ClinicDirectoryDto>> MapAsync(IQueryable<Clinic> query, CancellationToken ct)
    {
        var list = await query.OrderBy(c => c.Name).ToListAsync(ct);
        var adminIds = await db.UserRoleAssignments.Where(r => r.UserId == user.UserId && r.Role == UserRole.ClinicAdmin && r.RevokedAt == null && r.OrganizationId != null)
            .Select(r => r.OrganizationId!.Value).ToListAsync(ct);
        return list.Select(c => new ClinicDirectoryDto(c.Id, c.Name, c.Address, c.Phone, c.Status.ToString(), IsStaff,
            IsStaff && c.Status == ClinicStatus.Active && (user.IsInRole(UserRole.PlatformAdmin) || c.RepresentativeUserId == user.UserId || (user.IsInRole(UserRole.ClinicAdmin) && adminIds.Contains(c.Id))))).ToList();
    }

    public async Task<Result<IReadOnlyList<ClinicDirectoryDto>>> GetClinicsAsync(CancellationToken ct = default)
    {
        if (user.UserId == null) return Result<IReadOnlyList<ClinicDirectoryDto>>.Forbidden();
        return Result<IReadOnlyList<ClinicDirectoryDto>>.Ok(await MapAsync(await VisibleAsync(ct), ct));
    }

    public async Task<Result<ClinicDirectoryDto>> GetClinicAsync(Guid id, CancellationToken ct = default)
    {
        if (user.UserId == null) return Result<ClinicDirectoryDto>.Forbidden();
        var list = await MapAsync((await VisibleAsync(ct)).Where(c => c.Id == id), ct);
        return list.Count == 0 ? Result<ClinicDirectoryDto>.NotFound("Clínica no encontrada o sin acceso.") : Result<ClinicDirectoryDto>.Ok(list[0]);
    }

    public async Task<Result<IReadOnlyList<ClinicVeterinarianDto>>> GetVeterinariansAsync(Guid clinicId, CancellationToken ct = default)
    {
        var clinic = await GetClinicAsync(clinicId, ct);
        if (!clinic.Success || !clinic.Value!.CanPublishSlots) return Result<IReadOnlyList<ClinicVeterinarianDto>>.Forbidden();
        return Result<IReadOnlyList<ClinicVeterinarianDto>>.Ok(await ActiveVetsAsync(clinicId, ct));
    }

    /// <summary>Veterinarios verificados, no suspendidos y con membresía vigente. Solo nombre: nunca correo ni cédula.</summary>
    private Task<List<ClinicVeterinarianDto>> ActiveVetsAsync(Guid clinicId, CancellationToken ct) =>
        db.Users.Where(u => !u.IsSuspended && u.IsVerified && db.UserRoleAssignments.Any(r => r.UserId == u.Id && r.RevokedAt == null && (r.Role == UserRole.AttendingVet || r.Role == UserRole.EmergencyVet || r.Role == UserRole.ExternalVet)) && db.ClinicMembers.Any(m => m.ClinicId == clinicId && m.UserId == u.Id && m.LeftAt == null))
            .OrderBy(u => u.FullName).Select(u => new ClinicVeterinarianDto(u.Id, u.FullName)).ToListAsync(ct);

    /// <summary>Clínicas con al menos un horario libre futuro.</summary>
    // shortcut: compara las fechas en memoria porque SQLite (pruebas) no traduce comparaciones de DateTimeOffset; si los horarios publicados pasan de unos miles, mover el filtro a SQL Server.
    private async Task<HashSet<Guid>> ClinicsWithAvailabilityAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var free = await db.AvailabilitySlots.AsNoTracking().Where(s => !s.IsBooked).Select(s => new { s.ClinicId, s.StartTime }).ToListAsync(ct);
        return free.Where(s => s.StartTime > now).Select(s => s.ClinicId).ToHashSet();
    }

    public async Task<Result<PagedResult<ClinicSearchItemDto>>> SearchAsync(ClinicSearchQuery query, CancellationToken ct = default)
    {
        if (user.UserId == null) return Result<PagedResult<ClinicSearchItemDto>>.Forbidden();
        var page = Math.Max(1, query.Page);
        var text = query.Text is { Length: > ClinicSearchQuery.MaxTextLength } t ? t[..ClinicSearchQuery.MaxTextLength] : query.Text;
        var term = TextNormalizer.Normalize(text);

        var clinics = await VisibleAsync(ct);
        // Cada palabra debe aparecer (AND), en cualquier orden: "clinica jose" encuentra "Clínica … San José".
        foreach (var word in term.Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct().Take(8))
            clinics = clinics.Where(c => c.SearchText.Contains(word));
        if (query.Service is { } service && Enum.IsDefined(service))
            clinics = clinics.Where(c => db.ClinicServiceOfferings.Any(s => s.ClinicId == c.Id && s.Service == service));
        var available = await ClinicsWithAvailabilityAsync(ct);
        if (query.WithAvailability)
        {
            var availableIds = available.ToArray();
            clinics = clinics.Where(c => availableIds.Contains(c.Id));
        }

        var total = await clinics.CountAsync(ct);
        var rows = await clinics.OrderBy(c => c.Name).ThenBy(c => c.Id) // Id desempata: la paginación no repite ni salta clínicas
            .Skip((page - 1) * ClinicSearchQuery.PageSize).Take(ClinicSearchQuery.PageSize)
            .Select(c => new { c.Id, c.Name, c.Address, c.Phone }).ToListAsync(ct);

        var ids = rows.Select(r => r.Id).ToArray();
        var services = (await db.ClinicServiceOfferings.AsNoTracking().Where(s => ids.Contains(s.ClinicId)).ToListAsync(ct))
            .GroupBy(s => s.ClinicId).ToDictionary(g => g.Key, g => (IReadOnlyList<VetServiceType>)g.Select(s => s.Service).OrderBy(s => s).ToList());
        var items = rows.Select(r => new ClinicSearchItemDto(r.Id, r.Name, r.Address, r.Phone,
            services.GetValueOrDefault(r.Id) ?? Array.Empty<VetServiceType>(), available.Contains(r.Id), IsStaff)).ToList();
        return Result<PagedResult<ClinicSearchItemDto>>.Ok(new(items, total, page, ClinicSearchQuery.PageSize));
    }

    public async Task<Result<ClinicProfileDto>> GetProfileAsync(Guid id, CancellationToken ct = default)
    {
        var clinic = await GetClinicAsync(id, ct);
        if (!clinic.Success) return Result<ClinicProfileDto>.Fail(clinic.ErrorType, clinic.Errors.ToArray());
        var c = clinic.Value!;
        var email = await db.Clinics.Where(x => x.Id == id).Select(x => x.Email).SingleAsync(ct);
        var hours = (await db.ClinicOpeningHours.AsNoTracking().Where(h => h.ClinicId == id).ToListAsync(ct))
            .OrderBy(h => ((int)h.Day + 6) % 7) // lunes primero
            .Select(h => new OpeningHoursDto(h.Day, h.Opens, h.Closes)).ToList();
        var services = (await db.ClinicServiceOfferings.AsNoTracking().Where(s => s.ClinicId == id).Select(s => s.Service).ToListAsync(ct)).OrderBy(s => s).ToList();
        var canBook = user.IsInRole(UserRole.PetOwner) && c.Status == nameof(ClinicStatus.Active);
        return Result<ClinicProfileDto>.Ok(new(c, string.IsNullOrWhiteSpace(email) ? null : email, hours, services, await ActiveVetsAsync(id, ct), canBook, c.CanPublishSlots));
    }

    public async Task<Result<bool>> UpdateProfileAsync(UpdateClinicProfileCommand cmd, CancellationToken ct = default)
    {
        var clinic = await GetClinicAsync(cmd.ClinicId, ct);
        if (!clinic.Success) return Result<bool>.Fail(clinic.ErrorType, clinic.Errors.ToArray());
        if (!clinic.Value!.CanPublishSlots)
        {
            await audit.LogAsync(user.UserId!.Value, AuditAction.Update, "Clinic", cmd.ClinicId.ToString(), cmd.ClinicId, AuditLog.Results.Denied, null, ct);
            return Result<bool>.Forbidden();
        }

        var errors = new List<string>();
        var email = cmd.Email?.Trim();
        if (!string.IsNullOrEmpty(email) && (email.Length > 256 || !MailAddress.TryCreate(email, out var parsed) || parsed.Address != email))
            errors.Add("Indica un correo válido.");
        var phone = cmd.Phone?.Trim() ?? "";
        if (phone.Length > 0 && !PhonePattern.IsMatch(phone)) errors.Add("Indica un teléfono válido (7 a 30 dígitos, espacios, +, - o paréntesis).");
        var address = cmd.Address?.Trim() ?? "";
        if (address.Length > 200) errors.Add("La dirección admite como máximo 200 caracteres.");
        if (cmd.Hours.Any(h => !Enum.IsDefined(h.Day) || h.Opens >= h.Closes)) errors.Add("Cada horario debe cerrar después de abrir.");
        if (cmd.Hours.GroupBy(h => h.Day).Any(g => g.Count() > 1)) errors.Add("Cada día admite un solo horario.");
        if (cmd.Services.Any(s => !Enum.IsDefined(s))) errors.Add("Hay un servicio que no pertenece al catálogo.");
        if (errors.Count > 0) return Result<bool>.Invalid(errors.ToArray());

        var entity = await db.Clinics.Include(x => x.OpeningHours).Include(x => x.Services).SingleAsync(x => x.Id == cmd.ClinicId, ct);
        entity.Email = string.IsNullOrEmpty(email) ? null : email;
        entity.Phone = phone;
        entity.Address = address;

        // Diferencia por clave en vez de borrar y reinsertar: EF no permite dos instancias con la misma PK en un mismo guardado.
        var wantedHours = cmd.Hours.ToDictionary(h => h.Day);
        foreach (var h in entity.OpeningHours.Where(h => !wantedHours.ContainsKey(h.Day)).ToList()) entity.OpeningHours.Remove(h);
        foreach (var (day, h) in wantedHours)
        {
            var current = entity.OpeningHours.FirstOrDefault(x => x.Day == day);
            if (current == null) entity.OpeningHours.Add(new ClinicOpeningHours { ClinicId = entity.Id, Day = day, Opens = h.Opens, Closes = h.Closes });
            else { current.Opens = h.Opens; current.Closes = h.Closes; }
        }
        var wantedServices = cmd.Services.ToHashSet();
        foreach (var s in entity.Services.Where(s => !wantedServices.Contains(s.Service)).ToList()) entity.Services.Remove(s);
        foreach (var s in wantedServices.Except(entity.Services.Select(x => x.Service)))
            entity.Services.Add(new ClinicServiceOffering { ClinicId = entity.Id, Service = s });

        await db.SaveChangesAsync(ct);
        await audit.LogAsync(user.UserId!.Value, AuditAction.Update, "Clinic", entity.Id.ToString(), entity.Id, AuditLog.Results.Allowed, null, ct);
        return Result<bool>.Ok(true);
    }
}
