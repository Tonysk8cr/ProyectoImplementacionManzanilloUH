using System.ComponentModel.DataAnnotations;

namespace VetPlatform.API.ViewModels;

/// <summary>F41 / PBI #109: alta de expediente por el veterinario. Reutiliza los campos y reglas de la mascota.</summary>
public class ClinicalRecordFormViewModel : PetViewModel
{
    [Required(ErrorMessage = "El dueño es obligatorio: indique su cédula o correo.")]
    [StringLength(256, ErrorMessage = "La cédula o correo no puede exceder 256 caracteres.")]
    [Display(Name = "Cédula o correo del dueño")]
    public string OwnerLookup { get; set; } = string.Empty;

    [Range(typeof(bool), "true", "true", ErrorMessage = "Debe confirmar que el dueño autoriza su acceso al expediente.")]
    [Display(Name = "El dueño está presente y autoriza que yo quede como veterinario regente de este expediente.")]
    public bool OwnerConsent { get; set; }
}
