using Microsoft.EntityFrameworkCore;
using VetPlatform.Application.Common;
using VetPlatform.Application.Features.Audit;
using VetPlatform.Domain.Entities.Audit;
using VetPlatform.Domain.Enums;
using VetPlatform.Infrastructure.Data;
using Xunit;

namespace VetPlatform.Application.Tests;

public class T12AuditTests
{
    [Fact]
    public async Task CA02_CA03_Metadata_is_queryable_only_by_admin_and_read_is_audited()
    {
        using var f = new TestFixture();
        var admin = await f.SeedUserAsync(UserRole.PlatformAdmin);
        var owner = await f.SeedUserAsync(UserRole.PetOwner);
        using var scope = f.NewScope();
        var audit = f.Get<IAuditService>(scope);
        await audit.LogAsync(owner, AuditAction.Read, "Pet", "test-pet", null, AuditLog.Results.Allowed);
        f.CurrentUser.As(owner, UserRole.PetOwner);
        Assert.Equal(ErrorType.Forbidden, (await audit.SearchAsync("Pet", "test-pet", null, null, 1, 50)).ErrorType);
        f.CurrentUser.As(admin, UserRole.PlatformAdmin);
        var found = await audit.SearchAsync("Pet", "test-pet", null, null, 1, 50);
        var entry = Assert.Single(found.Value!.Items);
        Assert.Equal(owner, entry.ActorUserId);
        Assert.Equal(f.Clock.Now, entry.Timestamp);
        Assert.Equal("Read", entry.Action);
        Assert.Null(entry.Context);
        Assert.True(await f.Get<AppDbContext>(scope).AuditLogs.AnyAsync(a => a.ActorUserId == admin && a.ResourceType == "AuditLog"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CA05_Audit_cannot_be_modified_or_deleted(bool delete)
    {
        using var f = new TestFixture();
        var actor = await f.SeedUserAsync(UserRole.PlatformAdmin);
        using var scope = f.NewScope();
        await f.Get<IAuditService>(scope).LogAsync(actor, AuditAction.Read, "Pet", "test", null, AuditLog.Results.Allowed);
        var db = f.Get<AppDbContext>(scope);
        var entry = await db.AuditLogs.SingleAsync();
        if (delete) db.AuditLogs.Remove(entry); else entry.Result = "tampered";
        await Assert.ThrowsAsync<VetPlatform.Domain.Exceptions.BusinessRuleViolationException>(() => db.SaveChangesAsync());
    }
}
