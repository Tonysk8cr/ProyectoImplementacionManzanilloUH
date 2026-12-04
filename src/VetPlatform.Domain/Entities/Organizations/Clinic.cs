using VetPlatform.Domain.Common;
using VetPlatform.Domain.Enums;

namespace VetPlatform.Domain.Entities.Organizations;

public class Clinic : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public ClinicStatus Status { get; set; } = ClinicStatus.Active;
    public Guid RepresentativeUserId { get; set; }
    public string Address { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string? Email { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Nombre + dirección normalizados (F106). Se calcula siempre; EF lo guarda en cada alta o cambio.</summary>
    public string SearchText { get => TextNormalizer.Normalize(Name + " " + Address); private set { } }

    public ICollection<ClinicMember> Members { get; set; } = new List<ClinicMember>();
    public ICollection<ClinicOpeningHours> OpeningHours { get; set; } = new List<ClinicOpeningHours>();
    public ICollection<ClinicServiceOffering> Services { get; set; } = new List<ClinicServiceOffering>();
}
