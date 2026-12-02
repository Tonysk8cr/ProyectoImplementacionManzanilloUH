using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using VetPlatform.Domain.Entities.Identity;
using VetPlatform.Domain.Enums;
using VetPlatform.Infrastructure.Data;
using VetPlatform.Infrastructure.Security;

namespace VetPlatform.Web.Tests;

public class UiNavigationTests : IClassFixture<VetPlatformWebFactory>
{
    private readonly VetPlatformWebFactory _factory;
    public UiNavigationTests(VetPlatformWebFactory factory) => _factory = factory;

    private async Task<string> Seed(UserRole role)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = new User { Email = $"ui-{Guid.NewGuid():N}@test.com", FullName = "Cuenta de prueba", IsVerified = true,
            PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().Hash("Secreta1") };
        user.UserRoles.Add(new UserRoleAssignment { UserId = user.Id, Role = role });
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Email;
    }

    [Theory]
    [InlineData(UserRole.PetOwner, "/Pets", true, false)]
    [InlineData(UserRole.AttendingVet, "/ClinicAppointments", false, true)]
    [InlineData(UserRole.ClinicAdmin, "/ClinicAppointments", false, true)]
    [InlineData(UserRole.PlatformAdmin, "/ClinicAppointments", false, true)]
    [InlineData(UserRole.StoreOperator, "/StoreManagement", false, false)]
    public async Task Login_and_navigation_match_the_users_modules(UserRole role, string destination, bool owner, bool staff)
    {
        var email = await Seed(role);
        using var client = WebTestHelpers.CreateClient(_factory);
        var (token, _) = await WebTestHelpers.GetFormAsync(client, "/Account/Login");
        var login = await client.PostAsync("/Account/Login", WebTestHelpers.Form(token, ("Email", email), ("Password", "Secreta1")));
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Equal(destination, login.Headers.Location!.ToString());
        var home = await client.GetStringAsync("/");
        Assert.Equal(owner, home.Contains("href=\"/Appointments\""));
        Assert.Equal(owner, home.Contains("href=\"/Pets\""));
        Assert.Equal(owner, home.Contains("href=\"/OwnerProfile\""));
        Assert.Equal(owner, home.Contains("href=\"/MyReminders\""));
        Assert.Equal(staff, home.Contains("href=\"/ClinicAppointments\""));
    }

    [Fact]
    public async Task Requested_local_page_survives_the_login_form()
    {
        var email = await Seed(UserRole.PetOwner);
        using var client = WebTestHelpers.CreateClient(_factory);
        var requested = "/Appointments";
        var form = await client.GetStringAsync("/Account/Login?returnUrl=" + Uri.EscapeDataString(requested));
        var input = Regex.Match(form, "<input[^>]*name=\"ReturnUrl\"[^>]*>").Value;
        var value = WebUtility.HtmlDecode(Regex.Match(input, "value=\"([^\"]*)\"").Groups[1].Value);
        Assert.Equal(requested, value);
        var login = await client.PostAsync("/Account/Login", WebTestHelpers.Form(WebTestHelpers.AntiforgeryToken(form),
            ("Email", email), ("Password", "Secreta1"), ("ReturnUrl", value)));
        Assert.Equal(requested, login.Headers.Location!.ToString());
    }

    [Fact]
    public async Task External_return_url_does_not_redirect_outside_the_application()
    {
        var email = await Seed(UserRole.PetOwner);
        using var client = WebTestHelpers.CreateClient(_factory);
        var external = "https://outside.invalid/";
        var form = await client.GetStringAsync("/Account/Login?returnUrl=" + Uri.EscapeDataString(external));
        Assert.DoesNotContain(external, form);
        var response = await client.PostAsync("/Account/Login", WebTestHelpers.Form(WebTestHelpers.AntiforgeryToken(form),
            ("Email", email), ("Password", "Secreta1"), ("ReturnUrl", external)));
        Assert.Equal("/Pets", response.Headers.Location!.ToString());
    }
}
