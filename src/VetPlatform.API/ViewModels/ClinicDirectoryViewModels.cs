using System.ComponentModel.DataAnnotations;
using VetPlatform.Application.Common;
using VetPlatform.Application.Features.Organizations;
using VetPlatform.Domain.Enums;

namespace VetPlatform.API.ViewModels;

/// <summary>Nombres en español del catálogo de servicios y de los días (F106).</summary>
public static class ClinicDisplay
{
    public static string Name(this VetServiceType s) => s switch
    {
        VetServiceType.Consulta => "Consulta general",
        VetServiceType.Vacunacion => "Vacunación",
        VetServiceType.Cirugia => "Cirugía",
        VetServiceType.Emergencias => "Emergencias",
        VetServiceType.Laboratorio => "Laboratorio",
        VetServiceType.Imagenologia => "Imagenología",
        VetServiceType.Odontologia => "Odontología",
        VetServiceType.Estetica => "Estética y baño",
        VetServiceType.Hospitalizacion => "Hospitalización",
        _ => s.ToString(),
    };

    public static string Name(this DayOfWeek d) => d switch
    {
        DayOfWeek.Monday => "Lunes", DayOfWeek.Tuesday => "Martes", DayOfWeek.Wednesday => "Miércoles", DayOfWeek.Thursday => "Jueves",
        DayOfWeek.Friday => "Viernes", DayOfWeek.Saturday => "Sábado", _ => "Domingo",
    };

    /// <summary>Lunes a domingo.</summary>
    public static readonly DayOfWeek[] Week = { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday };
    public static readonly VetServiceType[] Services = Enum.GetValues<VetServiceType>();
}

public class ClinicSearchViewModel
{
    public string? Q { get; set; }
    public VetServiceType? Service { get; set; }
    public bool Disponible { get; set; }
    public PagedResult<ClinicSearchItemDto> Results { get; set; } = new(Array.Empty<ClinicSearchItemDto>(), 0, 1, ClinicSearchQuery.PageSize);
    public bool HasFilters => !string.IsNullOrWhiteSpace(Q) || Service != null || Disponible;
    public int TotalPages => Math.Max(1, (int)Math.Ceiling(Results.TotalCount / (double)Results.PageSize));
}

public class OpeningDayInput
{
    public DayOfWeek Day { get; set; }
    public bool Open { get; set; }
    public TimeOnly? Opens { get; set; }
    public TimeOnly? Closes { get; set; }
}

public class ClinicProfileFormViewModel
{
    [Microsoft.AspNetCore.Mvc.ModelBinding.Validation.ValidateNever]
    public string ClinicName { get; set; } = string.Empty;
    [EmailAddress(ErrorMessage = "Indica un correo válido."), StringLength(256)]
    public string? Email { get; set; }
    [StringLength(30, ErrorMessage = "El teléfono admite como máximo 30 caracteres.")]
    public string? Phone { get; set; }
    [StringLength(200, ErrorMessage = "La dirección admite como máximo 200 caracteres.")]
    public string? Address { get; set; }
    public List<OpeningDayInput> Days { get; set; } = new();
    public List<VetServiceType> Services { get; set; } = new();
}
