using System.Text;
using VetPlatform.Application.Common;

namespace VetPlatform.Application.Features.Reports;

/// <summary>Período en días locales de Costa Rica (UTC-6), ambos extremos incluidos.</summary>
public record AttentionReportQuery(DateOnly From, DateOnly To, Guid? VetUserId = null, string? Species = null);

public record AttentionRowDto(Guid ConsultationId, DateTimeOffset AttendanceDate, string Pet, string Species, string Vet, string SourceType);

public record VetOptionDto(Guid Id, string Name);

public record ReportFilterOptionsDto(IReadOnlyList<VetOptionDto> Vets, IReadOnlyList<string> Species);

public record DashboardDto(int CompletedAppointments, int PendingAppointments, int ActivePets);

/// <summary>PBI #59 (reporte de atenciones) y PBI #60 (tablero de indicadores). Solo PlatformAdmin.</summary>
public interface IReportService
{
    Task<Result<ReportFilterOptionsDto>> GetFilterOptionsAsync(CancellationToken ct = default);
    Task<Result<IReadOnlyList<AttentionRowDto>>> GetAttentionsAsync(AttentionReportQuery query, CancellationToken ct = default);
    Task<Result<DashboardDto>> GetDashboardAsync(CancellationToken ct = default);
}

public static class AttentionReportCsv
{
    public static string SourceLabel(string sourceType) => sourceType == "Emergency" ? "Emergencia" : "Rutina";

    public static string Build(IEnumerable<AttentionRowDto> rows)
    {
        var sb = new StringBuilder("Fecha,Mascota,Especie,Veterinario,Tipo\r\n");
        foreach (var r in rows)
            sb.AppendJoin(',', new[] { r.AttendanceDate.ToString("dd/MM/yyyy HH:mm"), r.Pet, r.Species, r.Vet, SourceLabel(r.SourceType) }.Select(Cell)).Append("\r\n");
        return sb.ToString();
    }

    private static string Cell(string value)
    {
        // Names are user input: a leading =, +, - or @ would run as a formula in Excel.
        if (value.Length > 0 && "=+-@\t\r".Contains(value[0])) value = "'" + value;
        return value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0 ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
    }
}
