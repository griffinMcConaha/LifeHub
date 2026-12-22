namespace LifeHub.Core.MediaVault.Entities;

/// <summary>What a watched item is: it picks where its price is looked up (decision 084).</summary>
public enum PriceWatchKind
{
    /// <summary>A record or CD on the MediaVault wishlist: the lowest Discogs listing.</summary>
    Record,
    /// <summary>A Steam (PC) game: the lowest price at the stores IsThereAnyDeal follows.</summary>
    SteamGame,
    /// <summary>A boxed console game (Switch 2 and the like): the lowest new Buy It Now listing on eBay.</summary>
    ConsoleGame,
    /// <summary>A LEGO set: the lowest new, sealed Buy It Now listing on eBay.</summary>
    Lego,
}

/// <summary>
/// Something the owner wants once it costs no more than <see cref="TargetPrice"/>. LifeHub checks its
/// price every 6 hours and sends one alert each time the price first drops to the target or lower.
/// Only the newest price is kept: each check replaces the last (Discogs' and eBay's terms ask apps
/// not to show or keep prices more than 6 hours old). LifeHub never buys anything.
/// </summary>
public class PriceWatch
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public PriceWatchKind Kind { get; set; }
    public decimal TargetPrice { get; set; }
    public string Currency { get; set; } = "USD";

    /// <summary>Records: the wishlist release whose Discogs price is used.</summary>
    public int? ReleaseId { get; set; }
    public Release? Release { get; set; }
    /// <summary>Steam games: the app id from the store page's address.</summary>
    public int? SteamAppId { get; set; }
    /// <summary>LEGO and console games: the words an eBay listing's title must contain, e.g. "LEGO 10333".</summary>
    public string? SearchWords { get; set; }

    /// <summary>The lowest price at the last check, or null when none was found.</summary>
    public decimal? Price { get; set; }
    /// <summary>Where <see cref="Price"/> was seen ("Discogs", "Steam", "eBay").</summary>
    public string? PriceSource { get; set; }
    /// <summary>The page showing that price, for the owner to look at (never to buy from automatically).</summary>
    public string? PriceUrl { get; set; }
    /// <summary>The listing or offer's own title, so the owner can tell it's the right thing.</summary>
    public string? PriceDetail { get; set; }
    public DateTime? CheckedAt { get; set; }
    /// <summary>Why the last check found no price ("eBay isn't set up"), or null.</summary>
    public string? CheckProblem { get; set; }

    /// <summary>The price the last alert was sent for. Cleared when the price goes back above the target.</summary>
    public decimal? AlertedPrice { get; set; }
    public DateTime? AlertedAt { get; set; }

    public DateTime AddedAt { get; set; }

    public bool IsUnderTarget => Price is { } p && p <= TargetPrice;
}
