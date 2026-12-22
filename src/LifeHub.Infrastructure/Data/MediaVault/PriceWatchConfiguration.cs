using LifeHub.Core.MediaVault.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LifeHub.Infrastructure.Data.MediaVault;

internal sealed class PriceWatchConfiguration : IEntityTypeConfiguration<PriceWatch>
{
    public void Configure(EntityTypeBuilder<PriceWatch> b)
    {
        b.ToTable("mv_price_watches");
        b.Property(x => x.Name).HasMaxLength(120);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Currency).HasMaxLength(3);
        b.Property(x => x.TargetPrice).HasPrecision(10, 2);
        b.Property(x => x.Price).HasPrecision(10, 2);
        b.Property(x => x.AlertedPrice).HasPrecision(10, 2);
        b.Property(x => x.SearchWords).HasMaxLength(120);
        b.Property(x => x.PriceSource).HasMaxLength(60);
        b.Property(x => x.PriceUrl).HasMaxLength(500);
        b.Property(x => x.PriceDetail).HasMaxLength(200);
        b.Property(x => x.CheckProblem).HasMaxLength(200);
        b.Ignore(x => x.IsUnderTarget);
        // A watched record goes when the record does.
        b.HasOne(x => x.Release).WithMany().HasForeignKey(x => x.ReleaseId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => x.ReleaseId).IsUnique();
    }
}
