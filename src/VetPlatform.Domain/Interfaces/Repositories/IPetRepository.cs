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

public interface IPetRepository : IBaseRepository<Pet>
{
    Task<Pet?> GetByQrCodeAsync(string qrCode, CancellationToken ct = default);
    Task<IReadOnlyList<Pet>> GetByOwnerAsync(Guid ownerId, CancellationToken ct = default);
    Task<IReadOnlyList<Pet>> GetByAttendingVetAsync(Guid vetUserId, CancellationToken ct = default);
    /// <summary>F41/T45: misma mascota = mismo dueño, nombre y especie (sin distinguir mayúsculas ni espacios extremos).</summary>
    Task<bool> ExistsForOwnerAsync(Guid ownerId, string name, string species, CancellationToken ct = default);
}
