using VetPlatform.Application.Features.Reports;

namespace VetPlatform.API.ViewModels;

public class AttentionReportViewModel
{
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public Guid? VetId { get; set; }
    public string? Species { get; set; }
    public ReportFilterOptionsDto Options { get; set; } = new([], []);
    public IReadOnlyList<AttentionRowDto> Rows { get; set; } = [];
}
