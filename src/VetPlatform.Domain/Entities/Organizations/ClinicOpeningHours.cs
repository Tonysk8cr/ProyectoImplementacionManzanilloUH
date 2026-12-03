namespace VetPlatform.Domain.Entities.Organizations;

/// <summary>Horario de atención de un día. PK (ClinicId, Day): como máximo un tramo por día.</summary>
public class ClinicOpeningHours
{
    public Guid ClinicId { get; set; }
    public DayOfWeek Day { get; set; }
    public TimeOnly Opens { get; set; }
    public TimeOnly Closes { get; set; }
}
