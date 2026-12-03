using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VetPlatform.Domain.Entities.Organizations;

namespace VetPlatform.Infrastructure.Data.Configurations;

public class ClinicConfiguration : IEntityTypeConfiguration<Clinic>
{
    public void Configure(EntityTypeBuilder<Clinic> b)
    {
        b.Property(x => x.Email).HasMaxLength(256);
        b.Property(x => x.SearchText).HasMaxLength(400).IsRequired().HasDefaultValue("");
        b.HasIndex(x => x.SearchText);
        b.HasMany(x => x.OpeningHours).WithOne().HasForeignKey(h => h.ClinicId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Services).WithOne().HasForeignKey(s => s.ClinicId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class ClinicOpeningHoursConfiguration : IEntityTypeConfiguration<ClinicOpeningHours>
{
    public void Configure(EntityTypeBuilder<ClinicOpeningHours> b) => b.HasKey(x => new { x.ClinicId, x.Day });
}

public class ClinicServiceOfferingConfiguration : IEntityTypeConfiguration<ClinicServiceOffering>
{
    public void Configure(EntityTypeBuilder<ClinicServiceOffering> b)
    {
        b.ToTable("ClinicServiceOfferings");
        b.HasKey(x => new { x.ClinicId, x.Service });
        b.HasIndex(x => new { x.Service, x.ClinicId }); // "clínicas que ofrecen X"
    }
}
