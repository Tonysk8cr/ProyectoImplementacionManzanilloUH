using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VetPlatform.Infrastructure.Data;
using Xunit;

namespace VetPlatform.Web.Tests;

public class ReminderUiTests : IClassFixture<VetPlatformWebFactory>
{
    private readonly VetPlatformWebFactory _factory;
    public ReminderUiTests(VetPlatformWebFactory factory) => _factory = factory;

    [Fact]
    public async Task Owner_can_schedule_read_and_cancel_care_and_other_owner_cannot_use_the_pet()
    {
        using var client = await WebTestHelpers.RegisterAndLoginAsync(_factory);
        var (petToken, _) = await WebTestHelpers.GetFormAsync(client, "/Pets/Create");
        var created = await client.PostAsync("/Pets/Create", WebTestHelpers.Form(petToken, ("Name", "Luna"), ("Species", "Gato")));
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var petId = Guid.Parse(created.Headers.Location!.ToString().Split('/').Last());
        var (token, _) = await WebTestHelpers.GetFormAsync(client, "/MyReminders");
        var scheduled = await client.PostAsync("/MyReminders/Schedule", WebTestHelpers.Form(token,
            ("PetId", petId.ToString()), ("Reason", "Desparasitación QA"), ("CareAt", DateTime.UtcNow.AddDays(2).ToString("yyyy-MM-ddTHH:mm"))));
        Assert.Equal(HttpStatusCode.Redirect, scheduled.StatusCode);
        Assert.Contains("Desparasitación QA", WebUtility.HtmlDecode(await client.GetStringAsync("/MyReminders")));
        Guid reminderId;
        using (var scope = _factory.Services.CreateScope())
            reminderId = (await scope.ServiceProvider.GetRequiredService<AppDbContext>().Notifications.SingleAsync(n => n.RelatedEntityId == petId)).Id;
        (token, _) = await WebTestHelpers.GetFormAsync(client, "/MyReminders");
        Assert.Equal(HttpStatusCode.Redirect, (await client.PostAsync("/MyReminders/Cancel", WebTestHelpers.Form(token, ("id", reminderId.ToString())))).StatusCode);
        Assert.Contains("Cancelado", await client.GetStringAsync("/MyReminders"));
        using var other = await WebTestHelpers.RegisterAndLoginAsync(_factory);
        Assert.DoesNotContain("Desparasitación QA", WebUtility.HtmlDecode(await other.GetStringAsync("/MyReminders")));
        (token, _) = await WebTestHelpers.GetFormAsync(other, "/MyReminders");
        var forbidden = await other.PostAsync("/MyReminders/Schedule", WebTestHelpers.Form(token,
            ("PetId", petId.ToString()), ("Reason", "No permitido"), ("CareAt", DateTime.UtcNow.AddDays(2).ToString("yyyy-MM-ddTHH:mm"))));
        Assert.Contains("Acceso denegado", WebUtility.HtmlDecode(await forbidden.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Out_of_range_local_date_returns_validation_instead_of_a_server_error()
    {
        using var client = await WebTestHelpers.RegisterAndLoginAsync(_factory);
        var (token, _) = await WebTestHelpers.GetFormAsync(client, "/MyReminders");
        var result = await client.PostAsync("/MyReminders/Schedule", WebTestHelpers.Form(token,
            ("PetId", Guid.NewGuid().ToString()), ("Reason", "Cuidado"), ("CareAt", "9999-12-31T23:59")));
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.Contains("fecha y hora válidas", WebUtility.HtmlDecode(await result.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Reminder_forms_require_login_and_antiforgery()
    {
        using var anonymous = WebTestHelpers.CreateClient(_factory);
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync("/MyReminders")).StatusCode);
        using var client = await WebTestHelpers.RegisterAndLoginAsync(_factory);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/MyReminders/Schedule", new FormUrlEncodedContent(new Dictionary<string, string>()))).StatusCode);
    }
}
