using System.ComponentModel.DataAnnotations;
namespace VetPlatform.API.ViewModels;

public class ConsultationFormViewModel
{
    public Guid PetId { get; set; }
    public string PetName { get; set; } = "";
    [Required] public DateTime? AttendedAt { get; set; }
    [Required, StringLength(10000)] public string Notes { get; set; } = "";
    [StringLength(5000)] public string? Instructions { get; set; }
}
public class PrescriptionFormViewModel
{
    public Guid PetId { get; set; }
    public Guid ConsultationId { get; set; }
    [Required, StringLength(200)] public string Medication { get; set; } = "";
    [Required, StringLength(100)] public string Dosage { get; set; } = "";
    [Required, StringLength(50)] public string Route { get; set; } = "";
    [Required, StringLength(100)] public string Frequency { get; set; } = "";
    [Range(1, 365)] public int DurationDays { get; set; } = 1;
}
public class AddendumFormViewModel
{
    public Guid PetId { get; set; }
    public Guid ConsultationId { get; set; }
    [Required, StringLength(500)] public string Reason { get; set; } = "";
    [Required, StringLength(10000)] public string Content { get; set; } = "";
}
public static class ClinicalLocalTime
{
    public static bool TryUtc(DateTime? value, out DateTimeOffset utc)
    {
        utc = default; if (value == null) return false;
        try { utc = new DateTimeOffset(DateTime.SpecifyKind(value.Value, DateTimeKind.Unspecified), TimeSpan.FromHours(-6)).ToUniversalTime(); return true; }
        catch (ArgumentException) { return false; }
    }
}
