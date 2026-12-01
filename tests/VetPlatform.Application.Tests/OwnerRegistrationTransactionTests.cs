using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using VetPlatform.Application.Features.Owners;
using VetPlatform.Domain.Entities.Identity;
using VetPlatform.Infrastructure.Data;
using Xunit;

namespace VetPlatform.Application.Tests;

public class OwnerRegistrationTransactionTests
{
    private sealed class RejectProfileInsert : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData data,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (data.Context!.ChangeTracker.Entries<OwnerProfile>().Any(e => e.State == EntityState.Added))
                throw new InvalidOperationException("Simulated owner profile persistence failure.");
            return base.SavingChangesAsync(data, result, cancellationToken);
        }
    }

    [Fact]
    public async Task Profile_failure_rolls_back_the_account_roles_and_audit()
    {
        using var fixture = new TestFixture(new RejectProfileInsert());
        using (var request = fixture.NewScope())
        {
            var svc = fixture.Get<IOwnerService>(request);
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.RegisterOwnerAsync(new(
                "rollback@test.com", "Secreta1", "Propietario de prueba", "101230456", "88887777", null)));
        }
        using var check = fixture.NewScope();
        var db = fixture.Get<AppDbContext>(check);
        Assert.False(await db.Users.AnyAsync());
        Assert.False(await db.UserRoleAssignments.AnyAsync());
        Assert.False(await db.OwnerProfiles.AnyAsync());
        Assert.False(await db.AuditLogs.AnyAsync());
    }
}
