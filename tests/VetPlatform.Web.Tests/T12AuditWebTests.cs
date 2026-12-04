using System.Net;
using Microsoft.Extensions.DependencyInjection;
using VetPlatform.Domain.Entities.Audit;
using VetPlatform.Domain.Entities.Identity;
using VetPlatform.Domain.Enums;
using VetPlatform.Infrastructure.Data;
using VetPlatform.Infrastructure.Security;

namespace VetPlatform.Web.Tests;

public class T12AuditWebTests(VetPlatformWebFactory factory) : IClassFixture<VetPlatformWebFactory>
{
    [Fact]
    public async Task CA03_Owner_cannot_open_audit_or_see_menu_link()
    {
        using var client = await WebTestHelpers.RegisterAndLoginAsync(factory);
        var response = await client.GetAsync("/AuditHistory");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("AccessDenied", response.Headers.Location!.ToString());
        Assert.DoesNotContain("/AuditHistory", await client.GetStringAsync("/"));
    }

    [Fact]
    public async Task CA02_CA04_Admin_can_filter_metadata_without_exposing_context_or_credentials()
    {
        var resource = Guid.NewGuid().ToString();
        string email;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = new User { Email = $"audit-{resource}@test.com", FullName = "Administrador QA", IsVerified = true,
                PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().Hash("Secreta1") };
            email = user.Email;
            user.UserRoles.Add(new UserRoleAssignment { UserId = user.Id, Role = UserRole.PlatformAdmin });
            db.Users.Add(user);
            db.AuditLogs.Add(new AuditLog { ActorUserId = user.Id, Action = AuditAction.Read, ResourceType = "Pet", ResourceId = resource,
                Timestamp = new DateTimeOffset(2026, 12, 3, 18, 0, 0, TimeSpan.Zero), Context = "PRIVATE-CONTEXT-MARKER" });
            await db.SaveChangesAsync();
        }
        using var client = WebTestHelpers.CreateClient(factory);
        var (token, _) = await WebTestHelpers.GetFormAsync(client, "/Account/Login");
        Assert.Equal(HttpStatusCode.Redirect, (await client.PostAsync("/Account/Login", WebTestHelpers.Form(token,
            ("Email", email), ("Password", "Secreta1")))).StatusCode);
        var html = WebUtility.HtmlDecode(await client.GetStringAsync($"/AuditHistory?resourceType=Pet&resourceId={resource}"));
        Assert.Contains(resource, html);
        Assert.Contains("03/12/2026 12:00:00", html);
        Assert.Contains("Permitido", html);
        Assert.DoesNotContain("PRIVATE-CONTEXT-MARKER", html);
        Assert.DoesNotContain("Secreta1", html);
        // Bug (prueba móvil 2026-12-03): "table-responsive" no existe en site.css; la tabla desbordaba a 618 px en 394 px.
        Assert.Contains("class=\"appointment-table-wrap\"", html);
        Assert.Contains("class=\"form-group\"", html);
        Assert.DoesNotContain("table-responsive", html);
        var empty = WebUtility.HtmlDecode(await client.GetStringAsync($"/AuditHistory?resourceId={Guid.NewGuid()}"));
        Assert.Contains("No hay operaciones", empty);
    }
}
