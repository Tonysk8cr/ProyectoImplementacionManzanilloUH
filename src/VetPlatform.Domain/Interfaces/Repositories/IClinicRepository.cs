using VetPlatform.Domain.Entities.Audit;
using VetPlatform.Domain.Entities.Clinical;
using VetPlatform.Domain.Entities.Emergency;
using VetPlatform.Domain.Entities.Identity;
using VetPlatform.Domain.Entities.Marketplace;
using VetPlatform.Domain.Entities.Notifications;
using VetPlatform.Domain.Entities.Organizations;
using VetPlatform.Domain.Entities.Scheduling;
using VetPlatform.Domain.Enums;

namespace VetPlatform.Domain.Interfaces.Repositories;

public interface IClinicRepository : IBaseRepository<Clinic>
{
    Task<Clinic?> GetWithMembersAsync(Guid id, CancellationToken ct = default);
    Task<ClinicMember?> GetActiveMemberAsync(Guid clinicId, Guid userId, CancellationToken ct = default);
    Task AddMemberAsync(ClinicMember member, CancellationToken ct = default);
    /// <summary>Clínica activa más antigua en la que el usuario es integrante vigente; null si no tiene.</summary>
    Task<Guid?> GetActiveClinicIdForMemberAsync(Guid userId, CancellationToken ct = default);
}
