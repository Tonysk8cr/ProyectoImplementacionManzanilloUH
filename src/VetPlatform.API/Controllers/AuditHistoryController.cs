using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetPlatform.Application.Features.Audit;

namespace VetPlatform.API.Controllers;

[Authorize(Roles = "PlatformAdmin")]
public class AuditHistoryController(IAuditService audit) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(string? resourceType, string? resourceId, int page = 1, CancellationToken ct = default)
    {
        if (resourceType?.Length > 100 || resourceId?.Length > 100) return BadRequest();
        var result = await audit.SearchAsync(resourceType, resourceId, null, null, page, 50, ct);
        if (!result.Success) return Forbid();
        ViewData["ResourceType"] = resourceType;
        ViewData["ResourceId"] = resourceId;
        return View(result.Value);
    }
}
