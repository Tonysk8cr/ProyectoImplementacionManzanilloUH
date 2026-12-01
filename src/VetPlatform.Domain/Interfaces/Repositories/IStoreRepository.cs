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

public interface IStoreRepository : IBaseRepository<Store>
{
    Task<IReadOnlyList<Store>> GetByOperatorAsync(Guid operatorUserId, CancellationToken ct = default);
    Task<IReadOnlyList<Store>> GetAllAsync(bool activeOnly, CancellationToken ct = default);
}
