namespace VetPlatform.API.ViewModels;

public record PetVetOption(Guid MemberId, string Clinic, string Vet);
public record PetVetViewModel(Guid PetId, string PetName, string? CurrentVet, IReadOnlyList<PetVetOption> Options);
