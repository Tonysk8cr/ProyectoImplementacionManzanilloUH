using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VetPlatform.Domain.Entities.Clinical;
using VetPlatform.Domain.Entities.Identity;
namespace VetPlatform.Infrastructure.Data.Configurations;

public class VaccinationConfiguration : IEntityTypeConfiguration<Vaccination>
{
    public void Configure(EntityTypeBuilder<Vaccination> b)
    {
        b.Property(x => x.Vaccine).HasMaxLength(200).IsRequired();
        b.Property(x => x.Batch).HasMaxLength(100);
        b.Property(x => x.Dose).HasMaxLength(100);
        b.Property(x => x.Notes).HasMaxLength(2000);
        b.HasOne<Pet>().WithMany().HasForeignKey(x => x.PetId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.VetUserId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.PetId, x.AppliedAt });
    }
}
