using LifeHub.Core.Cavs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LifeHub.Infrastructure.Data.Cavs;

// Tables are prefixed "cv_". Enums are stored as text.

internal sealed class CavsGameConfiguration : IEntityTypeConfiguration<CavsGame>
{
    public void Configure(EntityTypeBuilder<CavsGame> b)
    {
        b.ToTable("cv_games");
        b.Property(x => x.NbaGameId).HasMaxLength(40);
        b.Property(x => x.Opponent).HasMaxLength(60);
        b.Property(x => x.OpponentCode).HasMaxLength(8);
        b.Property(x => x.Label).HasMaxLength(80);
        b.Property(x => x.Note).HasMaxLength(500);
        b.Property(x => x.Plan).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => x.NbaGameId).IsUnique();
        b.HasIndex(x => x.TipOffUtc);
    }
}

internal sealed class CavsEventConfiguration : IEntityTypeConfiguration<CavsEvent>
{
    public void Configure(EntityTypeBuilder<CavsEvent> b)
    {
        b.ToTable("cv_events");
        b.Property(x => x.Title).HasMaxLength(200);
        b.Property(x => x.Place).HasMaxLength(300);
        b.Property(x => x.Notes).HasMaxLength(2000);
        b.HasIndex(x => x.StartsUtc);
    }
}
