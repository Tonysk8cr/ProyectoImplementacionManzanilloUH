using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using VetPlatform.Application.Features.Organizations;
using VetPlatform.Domain.Entities.Audit;
using VetPlatform.Domain.Enums;
using VetPlatform.Infrastructure.Data;
using Xunit;

namespace VetPlatform.Application.Tests;

public class T18RegencyTransactionTests
{
    private sealed class RejectAudit : SaveChangesInterceptor
    {
        public bool Enabled { get; set; }
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData data,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Enabled && data.Context!.ChangeTracker.Entries<AuditLog>().Any(e => e.State == EntityState.Added))
                throw new InvalidOperationException("Simulated audit failure");
            return base.SavingChangesAsync(data, result, cancellationToken);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Audit_failure_rolls_back_relationship_change_and_notification(bool assign)
    {
        var interceptor = new RejectAudit();
        using var fixture = new TestFixture(interceptor);
        var scenario = await ClinicalScenario.CreateAsync(fixture);
        fixture.CurrentUser.As(scenario.OwnerId, UserRole.PetOwner);
        int notifications;
        using (var before = fixture.NewScope())
            notifications = await fixture.Get<AppDbContext>(before).Notifications.CountAsync();
        interceptor.Enabled = true;
        using (var request = fixture.NewScope())
        {
            var service = fixture.Get<IVetRelationshipService>(request);
            if (assign)
                await Assert.ThrowsAsync<InvalidOperationException>(() => service.AssignAsync(new(scenario.PetId, scenario.VetId, scenario.ClinicId)));
            else
                await Assert.ThrowsAsync<InvalidOperationException>(() => service.RevokeAsync(new(scenario.PetId)));
        }
        using var check = fixture.NewScope();
        var db = fixture.Get<AppDbContext>(check);
        Assert.True(await db.AttendingVetRelationships.AnyAsync(r => r.PetId == scenario.PetId && r.IsActive));
        Assert.Equal(notifications, await db.Notifications.CountAsync());
    }

    [Fact]
    public async Task CA02_CA03_CA04_CA05_Access_is_scoped_revocable_and_owner_controlled()
    {
        using var f = new TestFixture();
        var a = await ClinicalScenario.CreateAsync(f);
        var b = await ClinicalScenario.CreateAsync(f);
        f.CurrentUser.As(a.VetId, UserRole.AttendingVet);
        using (var scope = f.NewScope())
        {
            var clinical = f.Get<VetPlatform.Application.Features.Clinical.IClinicalService>(scope);
            Assert.True((await clinical.GetHistoryAsync(a.PetId)).Success);
            Assert.False((await clinical.GetHistoryAsync(b.PetId)).Success);
            var relationships = f.Get<IVetRelationshipService>(scope);
            Assert.False((await relationships.AssignAsync(new(b.PetId, a.VetId, a.ClinicId))).Success);
            Assert.False((await relationships.RevokeAsync(new(a.PetId))).Success);
        }
        f.CurrentUser.As(a.OwnerId, UserRole.PetOwner);
        using (var scope = f.NewScope())
            Assert.True((await f.Get<IVetRelationshipService>(scope).RevokeAsync(new(a.PetId))).Success);
        f.CurrentUser.As(a.VetId, UserRole.AttendingVet);
        using var after = f.NewScope();
        Assert.False((await f.Get<VetPlatform.Application.Features.Clinical.IClinicalService>(after).GetHistoryAsync(a.PetId)).Success);
    }
}
