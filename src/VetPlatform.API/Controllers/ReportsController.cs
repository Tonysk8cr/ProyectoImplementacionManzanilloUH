using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetPlatform.API.ViewModels;
using VetPlatform.Application.Common;
using VetPlatform.Application.Features.Reports;

namespace VetPlatform.API.Controllers;

/// <summary>PBI #59 (reporte de atenciones) y PBI #60 (tablero de indicadores).</summary>
[Authorize(Roles = "PlatformAdmin")]
public class ReportsController(IReportService reports, TimeProvider time) : MvcControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var result = await reports.GetDashboardAsync(ct);
        return result.Success ? View(result.Value) : Forbid();
    }

    [HttpGet]
    public async Task<IActionResult> Attentions(DateOnly? from, DateOnly? to, Guid? vetId, string? species, CancellationToken ct)
    {
        var model = await BuildAsync(from, to, vetId, species, ct);
        if (model == null) return Forbid();
        if (!ModelState.IsValid) Response.StatusCode = 400;
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Export(DateOnly? from, DateOnly? to, Guid? vetId, string? species, CancellationToken ct)
    {
        var model = await BuildAsync(from, to, vetId, species, ct);
        if (model == null) return Forbid();
        if (!ModelState.IsValid) { Response.StatusCode = 400; return View(nameof(Attentions), model); }
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(AttentionReportCsv.Build(model.Rows))).ToArray(); // BOM so Excel reads tildes
        return File(bytes, "text/csv; charset=utf-8", $"reporte-atenciones-{model.From:yyyyMMdd}-{model.To:yyyyMMdd}.csv");
    }

    private async Task<AttentionReportViewModel?> BuildAsync(DateOnly? from, DateOnly? to, Guid? vetId, string? species, CancellationToken ct)
    {
        var options = await reports.GetFilterOptionsAsync(ct);
        if (!options.Success) return null;
        var today = DateOnly.FromDateTime(time.GetUtcNow().ToOffset(TimeSpan.FromHours(-6)).DateTime);
        var model = new AttentionReportViewModel
        {
            From = from ?? new DateOnly(today.Year, today.Month, 1), To = to ?? today,
            VetId = vetId, Species = species, Options = options.Value!
        };
        var result = await reports.GetAttentionsAsync(new AttentionReportQuery(model.From, model.To, vetId, species), ct);
        if (result.ErrorType == ErrorType.Forbidden) return null;
        if (result.Success) model.Rows = result.Value!;
        else AddErrors(result);
        return model;
    }
}
