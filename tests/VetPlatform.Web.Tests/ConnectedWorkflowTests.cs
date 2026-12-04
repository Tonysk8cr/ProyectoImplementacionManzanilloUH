using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VetPlatform.Domain.Entities.Identity;
using VetPlatform.Domain.Enums;
using VetPlatform.Infrastructure.Data;
using VetPlatform.Infrastructure.Security;
using Xunit;
namespace VetPlatform.Web.Tests;

public class ConnectedWorkflowTests : IClassFixture<VetPlatformWebFactory>
{
    private readonly VetPlatformWebFactory _factory;
    public ConnectedWorkflowTests(VetPlatformWebFactory factory) => _factory = factory;
    private async Task<(HttpClient Client, Guid Id)> User(UserRole role)
    {
        using var scope = _factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var u = new User { Email = $"flow-{Guid.NewGuid():N}@test.com", FullName = $"Prueba {role}", PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().Hash("Secreta1"), IsVerified = true };
        u.UserRoles.Add(new UserRoleAssignment { UserId = u.Id, Role = role }); db.Users.Add(u); await db.SaveChangesAsync();
        var client = WebTestHelpers.CreateClient(_factory); var (token, _) = await WebTestHelpers.GetFormAsync(client, "/Account/Login");
        var login = await client.PostAsync("/Account/Login", WebTestHelpers.Form(token, ("Email", u.Email), ("Password", "Secreta1"))); Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        return (client, u.Id);
    }
    private static async Task<HttpResponseMessage> Post(HttpClient client, string form, string action, params (string Key, string Value)[] fields)
    {
        var (token, _) = await WebTestHelpers.GetFormAsync(client, form);
        return await client.PostAsync(action, WebTestHelpers.Form(token, fields));
    }
    private static void Redirected(HttpResponseMessage response) => Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

    [Fact]
    public async Task Clinic_to_reservation_reschedule_clinical_record_and_revocation_are_connected()
    {
        var (admin, adminId) = await User(UserRole.PlatformAdmin); using var adminClient = admin;
        var (vet, vetId) = await User(UserRole.AttendingVet); using var vetClient = vet;
        var (owner, _) = await User(UserRole.PetOwner); using var ownerClient = owner;
        var created = await Post(admin, "/ClinicAdministration/Create", "/ClinicAdministration/Create", ("Name", "Clínica del flujo"), ("Address", "San José"), ("Phone", "22223333"), ("RepresentativeUserId", adminId.ToString())); Redirected(created);
        var clinicId = Guid.Parse(created.Headers.Location!.ToString().Split('/').Last());
        var memberPage = $"/ClinicAdministration/Members?clinicId={clinicId}";
        Redirected(await Post(admin, memberPage, "/ClinicAdministration/AddMember", ("clinicId", clinicId.ToString()), ("userId", vetId.ToString())));
        var start = DateTimeOffset.UtcNow.AddDays(2).ToOffset(TimeSpan.FromHours(-6));
        for (var i = 0; i < 2; i++) Redirected(await Post(admin, $"/Clinics/{clinicId}", $"/Clinics/{clinicId}/availability", ("VetUserId", vetId.ToString()), ("StartTime", start.AddHours(i).ToString("yyyy-MM-ddTHH:mm")), ("EndTime", start.AddHours(i).AddMinutes(30).ToString("yyyy-MM-ddTHH:mm"))));
        Assert.Contains("Clínica del flujo", WebUtility.HtmlDecode(await owner.GetStringAsync("/Clinics?q=clinica")));
        var pet = await Post(owner, "/Pets/Create", "/Pets/Create", ("Name", "Doggie de prueba"), ("Species", "Perro")); Redirected(pet); var petId = Guid.Parse(pet.Headers.Location!.ToString().Split('/').Last());
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var member = await db.ClinicMembers.SingleAsync(m => m.ClinicId == clinicId && m.UserId == vetId);
            Redirected(await Post(owner, $"/PetVet?petId={petId}", "/PetVet/Assign", ("petId", petId.ToString()), ("memberId", member.Id.ToString()), ("consent", "true")));
        }
        Guid first, second;
        using (var scope = _factory.Services.CreateScope())
        {
            var slots = await scope.ServiceProvider.GetRequiredService<AppDbContext>().AvailabilitySlots.Where(s => s.ClinicId == clinicId).ToListAsync();
            slots = slots.OrderBy(s => s.StartTime).ToList(); first = slots[0].Id; second = slots[1].Id;
        }
        var booking = $"/Appointments?petId={petId}&clinicId={clinicId}&date={start:yyyy-MM-dd}&reason=Consulta";
        Redirected(await Post(owner, booking, "/Appointments/Confirm", ("PetId", petId.ToString()), ("ClinicId", clinicId.ToString()), ("Date", start.ToString("yyyy-MM-dd")), ("SlotId", first.ToString()), ("Reason", "Consulta del flujo")));
        Guid appointmentId;
        using (var scope = _factory.Services.CreateScope()) appointmentId = (await scope.ServiceProvider.GetRequiredService<AppDbContext>().Appointments.SingleAsync(a => a.PetId == petId)).Id;
        Redirected(await Post(owner, $"/MyAppointments/Reschedule/{appointmentId}", "/MyAppointments/Reschedule", ("id", appointmentId.ToString()), ("slotId", second.ToString())));
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>(); Assert.False((await db.AvailabilitySlots.SingleAsync(s => s.Id == first)).IsBooked); Assert.True((await db.AvailabilitySlots.SingleAsync(s => s.Id == second)).IsBooked);
            Assert.Equal(second, (await db.Appointments.SingleAsync(a => a.Id == appointmentId)).SlotId);
        }
        var attended = await Post(vet, $"/ClinicalCare/Create?petId={petId}", $"/ClinicalCare/Create?petId={petId}", ("AttendedAt", DateTimeOffset.UtcNow.AddMinutes(-10).ToOffset(TimeSpan.FromHours(-6)).ToString("yyyy-MM-ddTHH:mm")), ("Notes", "Atención del flujo"), ("Instructions", "Indicaciones registradas")); Redirected(attended);
        var consultationId = Guid.Parse(attended.Headers.Location!.ToString().Split('/').Last());
        var prescription = $"/ClinicalCare/Prescription?petId={petId}&consultationId={consultationId}";
        var incomplete = await Post(vet, prescription, prescription, ("Medication", ""), ("Dosage", "Dosis registrada"), ("Route", "Oral"), ("Frequency", "Diaria"), ("DurationDays", "3"));
        Assert.Equal(HttpStatusCode.OK, incomplete.StatusCode);
        using (var scope = _factory.Services.CreateScope())
            Assert.False(await scope.ServiceProvider.GetRequiredService<AppDbContext>().Prescriptions.AnyAsync(p => p.ConsultationId == consultationId));
        Redirected(await Post(vet, prescription, prescription, ("Medication", "Medicamento QA"), ("Dosage", "Dosis registrada"), ("Route", "Vía registrada"), ("Frequency", "Frecuencia registrada"), ("DurationDays", "3")));
        var vaccine = $"/Vaccinations/Create?petId={petId}";
        Redirected(await Post(vet, vaccine, vaccine, ("Vaccine", "Vacuna QA"), ("Batch", "LOTE-QA"), ("AppliedAt", DateTimeOffset.UtcNow.AddMinutes(-10).ToOffset(TimeSpan.FromHours(-6)).ToString("yyyy-MM-ddTHH:mm")), ("NextDoseAt", start.AddDays(30).ToString("yyyy-MM-ddTHH:mm"))));
        Assert.Contains("Vacuna QA", await owner.GetStringAsync($"/Vaccinations?petId={petId}"));
        Assert.Contains("Medicamento QA", await owner.GetStringAsync(attended.Headers.Location));
        var qr = await owner.GetAsync($"/Pets/{petId}/qr"); Assert.Equal("image/svg+xml", qr.Content.Headers.ContentType!.MediaType); Assert.Contains("<svg", await qr.Content.ReadAsStringAsync());
        Redirected(await Post(owner, $"/PetVet?petId={petId}", "/PetVet/Revoke", ("petId", petId.ToString())));
        Assert.Equal(HttpStatusCode.Redirect, (await vet.GetAsync($"/ClinicalCare/Create?petId={petId}")).StatusCode);
        Assert.Contains("Vacuna QA", await owner.GetStringAsync($"/Vaccinations?petId={petId}"));
        Redirected(await Post(owner, "/MyAppointments", "/MyAppointments/Cancel", ("id", appointmentId.ToString())));
    }
}
