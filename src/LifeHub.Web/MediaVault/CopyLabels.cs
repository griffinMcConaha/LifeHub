using LifeHub.Core.MediaVault;

namespace LifeHub.Web.MediaVault;

/// <summary>
/// What the two Goldmine grades are called for a format. The scale is the same; a CD has a disc
/// and a case with its insert, a cassette a tape and a case with its J-card, a record a record and
/// a sleeve. Books, films and games aren't graded at all.
/// </summary>
public sealed record GradeLabels(string Media, string Sleeve)
{
    public string MediaGrade => Media + " grade";
    public string SleeveGrade => Sleeve + " grade";

    public static GradeLabels For(ReleaseFormat format) => format switch
    {
        ReleaseFormat.CD => new("Disc", "Case & insert"),
        ReleaseFormat.Cassette => new("Tape", "Case & J-card"),
        _ => new("Record", "Sleeve"),
    };

    public static bool Graded(MediaType type) => type == MediaType.Music;
}

/// <summary>How a copy came to you, and how the price, place and date fields read for it.</summary>
public static class AcquisitionText
{
    /// <summary>The choices, in order. Null (not said) reads as "Bought".</summary>
    public static readonly (Acquisition? Value, string Label)[] Choices =
        [(null, "Bought"), (Acquisition.Gift, "Gift"), (Acquisition.Inherited, "Inherited"), (Acquisition.Unknown, "Don't know")];

    public static string Label(Acquisition? a) => Choices.FirstOrDefault(c => c.Value == a).Label ?? "Bought";

    /// <summary>Bought copies have a price; gifts and inherited ones don't, and an unknown one has nothing to fill in.</summary>
    public static bool HasPrice(Acquisition? a) => a is null or Acquisition.Bought;

    public static bool HasPlaceAndDate(Acquisition? a) => a != Acquisition.Unknown;

    public static string PlaceLabel(Acquisition? a) => a switch
    {
        Acquisition.Gift => "From",
        Acquisition.Inherited => "From",
        _ => "Bought at",
    };

    public static string DateLabel(Acquisition? a) => HasPrice(a) ? "Purchase date" : "Date you got it";

    /// <summary>The "Paid" line on a copy: "$12 at Amoeba", "Inherited from Grandpa", "Don't know".</summary>
    public static string Summary(Acquisition? a, string price, string? place) => a switch
    {
        Acquisition.Gift => "Gift" + (place is { Length: > 0 } p ? " from " + p : ""),
        Acquisition.Inherited => "Inherited" + (place is { Length: > 0 } p ? " from " + p : ""),
        Acquisition.Unknown => "Don't know",
        _ => price + (place is { Length: > 0 } p ? " at " + p : ""),
    };
}
