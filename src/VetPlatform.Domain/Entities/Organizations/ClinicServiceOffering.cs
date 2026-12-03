using VetPlatform.Domain.Enums;

namespace VetPlatform.Domain.Entities.Organizations;

/// <summary>Servicio que ofrece una clínica. PK (ClinicId, Service): un servicio no se repite.</summary>
public class ClinicServiceOffering
{
    public Guid ClinicId { get; set; }
    public VetServiceType Service { get; set; }
}
