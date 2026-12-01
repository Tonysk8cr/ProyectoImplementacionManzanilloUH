using VetPlatform.Domain.Common;
namespace VetPlatform.Domain.Entities.Clinical;

public class Vaccination : BaseEntity, IImmutableRecord
{
    public Guid PetId { get; set; }
    public Guid VetUserId { get; set; }
    public string Vaccine { get; set; } = "";
    public string? Batch { get; set; }
    public string? Dose { get; set; }
    public DateTimeOffset AppliedAt { get; set; }
    public DateTimeOffset? NextDoseAt { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
