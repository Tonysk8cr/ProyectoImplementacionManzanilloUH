namespace VetPlatform.Application.Features.Clinical;

public record CreatePetCommand(Guid OwnerId, string Name, string Species, string? Breed, DateOnly? BirthDate);

/// <summary>F41 / PBI #109: el veterinario registra el expediente de una mascota nueva y lo asocia a un dueño ya registrado.</summary>
/// <param name="OwnerLookup">Cédula o correo del dueño registrado.</param>
/// <param name="OwnerConsent">El dueño, presente, autoriza que el veterinario quede como regente del expediente.</param>
public record RegisterClinicalRecordCommand(string OwnerLookup, string Name, string Species, string? Breed, DateOnly? BirthDate, bool OwnerConsent);
