using LifeHub.Core.Closet;
using LifeHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.Closet;

/// <summary>The public demo's closet: made-up pieces and brands, one of them still to check. A real install starts empty.</summary>
public sealed class ClosetSampleData(IDbContextFactory<LifeHubDbContext> dbFactory, TimeProvider clock)
{
    public async Task EnsureSeededAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (!await db.ClothingItems.AnyAsync(ct)) await SeedAsync(ct);
    }

    public async Task SeedAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        ClothingItem Piece(ClothingKind kind, ClothingColor color, string? size, string? brand = null, ClothingPattern pattern = ClothingPattern.Solid, ClothingColor? second = null, string? name = null) =>
            new() { Kind = kind, Color = color, SecondColor = second, Pattern = pattern, Size = size, Brand = brand, Name = name, Checked = true, CreatedAt = now, UpdatedAt = now };

        var toCheck = Piece(ClothingKind.Hoodie, ClothingColor.Navy, null, "Northfield", ClothingPattern.Graphic);
        toCheck.Checked = false;
        toCheck.Unsure = ClosetFields.Brand + "," + ClosetFields.Color;

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        db.ClothingItems.AddRange(
            Piece(ClothingKind.Tee, ClothingColor.White, "M", "Northfield"),
            Piece(ClothingKind.Tee, ClothingColor.Black, "M"),
            Piece(ClothingKind.Tee, ClothingColor.Gray, "M", "Alder & Co", ClothingPattern.Striped, ClothingColor.White),
            Piece(ClothingKind.Shirt, ClothingColor.Red, "M", "Alder & Co", ClothingPattern.Plaid, ClothingColor.Black, "Campfire flannel"),
            Piece(ClothingKind.Shirt, ClothingColor.LightBlue, "M"),
            Piece(ClothingKind.Sweater, ClothingColor.Green, "L"),
            Piece(ClothingKind.Jacket, ClothingColor.Brown, "L", "Ridgeline"),
            Piece(ClothingKind.Jeans, ClothingColor.Blue, "32x30", "Alder & Co"),
            Piece(ClothingKind.Pants, ClothingColor.Tan, null),
            Piece(ClothingKind.Sneakers, ClothingColor.White, "10.5", "Ridgeline"),
            Piece(ClothingKind.Boots, ClothingColor.Brown, "10.5"),
            Piece(ClothingKind.Hat, ClothingColor.Black, null, name: "Winter beanie"),
            toCheck);
        await db.SaveChangesAsync(ct);
    }
}
