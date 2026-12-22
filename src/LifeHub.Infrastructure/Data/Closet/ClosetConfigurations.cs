using LifeHub.Core.Closet;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LifeHub.Infrastructure.Data.Closet;

// Tables are prefixed "cl_". Enums are stored as text.

internal sealed class ClothingItemConfiguration : IEntityTypeConfiguration<ClothingItem>
{
    public void Configure(EntityTypeBuilder<ClothingItem> b)
    {
        b.ToTable("cl_items");
        b.Property(x => x.Name).HasMaxLength(ClothingItem.NameLength);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Color).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.SecondColor).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Pattern).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Brand).HasMaxLength(ClothingItem.BrandLength);
        b.Property(x => x.Size).HasMaxLength(ClothingItem.SizeLength);
        b.Property(x => x.Material).HasMaxLength(ClothingItem.MaterialLength);
        b.Property(x => x.Notes).HasMaxLength(ClothingItem.NotesLength);
        b.Property(x => x.PhotoPath).HasMaxLength(300);
        b.Property(x => x.TagPhotoPath).HasMaxLength(300);
        b.Property(x => x.Unsure).HasMaxLength(100);
        b.Ignore(x => x.PhotoWaiting);
        b.Ignore(x => x.TagWaiting);
        b.Ignore(x => x.Reading);
    }
}

internal sealed class ClothingWearConfiguration : IEntityTypeConfiguration<ClothingWear>
{
    public void Configure(EntityTypeBuilder<ClothingWear> b)
    {
        b.ToTable("cl_wears");
        b.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.ItemId, x.Date }).IsUnique();
        b.HasIndex(x => x.Date);
    }
}
