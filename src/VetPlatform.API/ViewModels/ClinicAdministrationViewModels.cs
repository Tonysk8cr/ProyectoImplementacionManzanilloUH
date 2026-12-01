using System.ComponentModel.DataAnnotations;
namespace VetPlatform.API.ViewModels;

public record ClinicUserOption(Guid Id, string Name, string Email);
public class CreateClinicViewModel
{
    [Required, StringLength(200)] public string Name { get; set; } = "";
    [Required] public Guid? RepresentativeUserId { get; set; }
    [Required, StringLength(300)] public string Address { get; set; } = "";
    [Required, StringLength(30)] public string Phone { get; set; } = "";
    public IReadOnlyList<ClinicUserOption> Representatives { get; set; } = Array.Empty<ClinicUserOption>();
}
public record ClinicMembersViewModel(Guid ClinicId, string Clinic, IReadOnlyList<ClinicUserOption> Members, IReadOnlyList<ClinicUserOption> Candidates);
public class CreateVetViewModel
{
    [Required, StringLength(200)] public string FullName { get; set; } = "";
    [Required, EmailAddress] public string Email { get; set; } = "";
    [Required, DataType(DataType.Password), MinLength(8)] public string Password { get; set; } = "";
    public bool Verified { get; set; }
}
