using System.Globalization;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Lookup;

namespace LifeHub.Infrastructure.MediaVault.External.Fakes;

/// <summary>One pressing in the offline catalog. Every artist, album and label here is fictional.</summary>
public sealed record FixturePressing
{
    public required string Key { get; init; }
    public required string Title { get; init; }
    public required string Artist { get; init; }
    public required int Master { get; init; }
    public required int DiscogsId { get; init; }
    public Guid? MusicBrainzId { get; init; }
    public required int Year { get; init; }
    public required string Country { get; init; }
    public required string Label { get; init; }
    public required string CatalogNumber { get; init; }
    public required string Barcode { get; init; }
    public ReleaseFormat Format { get; init; } = ReleaseFormat.Vinyl;
    public MediaType MediaType { get; init; } = MediaType.Music;
    public required string FormatDisplay { get; init; }
    public string? Notes { get; init; }
    public required string[] Genres { get; init; }
    public required MediumInfo[] Media { get; init; }
    public IdentifierInfo[] Runouts { get; init; } = [];
    public decimal BasePrice { get; init; } = 20m;
    /// <summary>Two colours for the generated cover.</summary>
    public required (string A, string B) Palette { get; init; }

    public string GroupId => $"discogs-master:{Master}";
}

/// <summary>
/// The fixture data behind the fake MusicBrainz and Discogs clients, the sample data and demo mode.
/// Fictional on purpose: nothing personal or copyrighted ships in the image.
/// </summary>
public static class FixtureCatalog
{
    public const string CoverHost = "fixtures.lifehub.invalid";

    public static Uri CoverUrl(FixturePressing p, bool thumb) => new($"https://{CoverHost}/cover/{p.Key}{(thumb ? "-250" : "-1200")}.svg");

    private static MediumInfo M(int number, string format, params string[] tracks) =>
        new(number, format, tracks.Select(t =>
        {
            var parts = t.Split('|');
            return new TrackInfo(parts[0], parts[1], parts.Length > 2 ? ParseLength(parts[2]) : null);
        }).ToList());

    private static int? ParseLength(string s)
    {
        var p = s.Split(':');
        return int.Parse(p[0], CultureInfo.InvariantCulture) * 60 + int.Parse(p[1], CultureInfo.InvariantCulture);
    }

    private static IdentifierInfo Runout(string value, string description) => new(IdentifierType.MatrixRunout, value, description);

    /// <summary>Appends a valid EAN-13 check digit to 12 digits.</summary>
    internal static string Ean(string twelve)
    {
        var sum = 0;
        for (var i = 0; i < 12; i++) sum += (twelve[i] - '0') * (i % 2 == 0 ? 1 : 3);
        return twelve + ((10 - sum % 10) % 10).ToString(CultureInfo.InvariantCulture);
    }

    private static readonly MediumInfo[] HarbourLightsMedia =
    [
        M(1, "LP", "A1|Harbour Lights|4:30", "A2|Paper Gulls|4:05", "A3|The Long Pier|4:20", "B1|Tidewater|5:00", "B2|Salt on the Glass|4:40", "B3|Ferry Bells|4:15"),
        M(2, "LP", "C1|Lamplighter|4:00", "C2|North Wall|4:50", "C3|Fog Signal|4:10", "D1|Shipping Forecast|5:10", "D2|Undertow|4:20", "D3|Keepers|3:53", "D4|Harbour Lights (Reprise)|5:20"),
    ];

    public static IReadOnlyList<FixturePressing> Pressings { get; } =
    [
        new()
        {
            Key = "harbour-uk79", Title = "Harbour Lights", Artist = "The Lantern Choir", Master = 9001, DiscogsId = 700101,
            MusicBrainzId = Guid.Parse("6a1d3c55-1f0e-4b7a-9a0c-0d1b2c3e4f01"),
            Year = 1979, Country = "UK", Label = "Tidewater Records", CatalogNumber = "TWLP 201", Barcode = Ean("501234567890"),
            FormatDisplay = "2 × Vinyl, LP, Album, Gatefold", Genres = ["Rock", "Folk Rock"], Media = HarbourLightsMedia,
            Runouts =
            [
                Runout("ST-A-791234-A1 STERLING RL", "Side A, etched"), Runout("ST-B-791235-B1 STERLING RL", "Side B, etched"),
                Runout("ST-C-791236-A1 STERLING RL", "Side C, etched"), Runout("ST-D-791237-A1 STERLING RL", "Side D, etched"),
            ],
            BasePrice = 34m, Palette = ("#1C3D5A", "#F2B45C"),
        },
        new()
        {
            Key = "harbour-uk81", Title = "Harbour Lights", Artist = "The Lantern Choir", Master = 9001, DiscogsId = 700102,
            Year = 1981, Country = "UK", Label = "Tidewater Records", CatalogNumber = "TWLP 201", Barcode = Ean("501234567890"),
            FormatDisplay = "2 × Vinyl, LP, Album, Reissue", Notes = "Reissue", Genres = ["Rock", "Folk Rock"], Media = HarbourLightsMedia,
            Runouts =
            [
                Runout("ST-A-791234-A3 RE1 ▽", "Side A, etched"), Runout("ST-B-791235-B2 RE1 ▽", "Side B, etched"),
                Runout("ST-C-791236-A2 RE1 ▽", "Side C, etched"), Runout("ST-D-791237-A2 RE1 ▽", "Side D, etched"),
            ],
            BasePrice = 22m, Palette = ("#1C3D5A", "#F2B45C"),
        },
        new()
        {
            Key = "harbour-us79", Title = "Harbour Lights", Artist = "The Lantern Choir", Master = 9001, DiscogsId = 700103,
            Year = 1979, Country = "US", Label = "Lantern North", CatalogNumber = "LNC-4410", Barcode = Ean("075678441001"),
            FormatDisplay = "2 × Vinyl, LP, Album", Genres = ["Rock", "Folk Rock"], Media = HarbourLightsMedia,
            Runouts =
            [
                Runout("LNC 4410-A  MASTERDISK", "Side A, stamped"), Runout("LNC 4410-B  MASTERDISK", "Side B, stamped"),
                Runout("LNC 4410-C  MASTERDISK", "Side C, stamped"), Runout("LNC 4410-D  MASTERDISK", "Side D, stamped"),
            ],
            BasePrice = 26m, Palette = ("#1C3D5A", "#F2B45C"),
        },
        new()
        {
            Key = "salt-lp", Title = "Salt & Static", Artist = "Mira Okafor", Master = 9002, DiscogsId = 700201,
            MusicBrainzId = Guid.Parse("6a1d3c55-1f0e-4b7a-9a0c-0d1b2c3e4f02"),
            Year = 2016, Country = "UK", Label = "Copper Sky", CatalogNumber = "CSKY 014", Barcode = Ean("505678901234"),
            FormatDisplay = "Vinyl, LP, Album, 180g", Notes = "180g", Genres = ["Electronic", "Soul"],
            Media = [M(1, "LP", "A1|Static Bloom|3:58", "A2|Undertow Radio|4:12", "A3|Salt|3:31", "A4|Night Bus|4:44", "A5|Interlude (Tape)", "B1|Halogen|4:05", "B2|Copper Wire|5:12", "B3|All the Quiet|3:49", "B4|Shoreline|4:33", "B5|Static (Reprise)|2:10")],
            Runouts = [Runout("CSKY 014 A1 · PRC-W", "Side A, etched"), Runout("CSKY 014 B1 · PRC-W", "Side B, etched")],
            BasePrice = 28m, Palette = ("#3B1F4A", "#A68BFF"),
        },
        new()
        {
            Key = "salt-cd", Title = "Salt & Static", Artist = "Mira Okafor", Master = 9002, DiscogsId = 700202,
            MusicBrainzId = Guid.Parse("6a1d3c55-1f0e-4b7a-9a0c-0d1b2c3e4f03"),
            Year = 2016, Country = "Europe", Label = "Copper Sky", CatalogNumber = "CSKYCD 014", Barcode = Ean("505678901241"),
            Format = ReleaseFormat.CD, FormatDisplay = "CD, Album", Genres = ["Electronic", "Soul"],
            Media = [M(1, "CD", "1|Static Bloom|3:58", "2|Undertow Radio|4:12", "3|Salt|3:31", "4|Night Bus|4:44", "5|Interlude (Tape)|1:02", "6|Halogen|4:05", "7|Copper Wire|5:12", "8|All the Quiet|3:49", "9|Shoreline|4:33", "10|Static (Reprise)|2:10")],
            Runouts = [Runout("CSKYCD014 01 IFPI L042", "Mastering SID area"), Runout("IFPI 94A1", "Mould SID")],
            BasePrice = 9m, Palette = ("#3B1F4A", "#A68BFF"),
        },
        new()
        {
            Key = "satellite-cd", Title = "Satellite Hymns", Artist = "Low Orbit", Master = 9003, DiscogsId = 700301,
            MusicBrainzId = Guid.Parse("6a1d3c55-1f0e-4b7a-9a0c-0d1b2c3e4f04"),
            Year = 1994, Country = "UK", Label = "Parallax", CatalogNumber = "PLX CD 7", Barcode = Ean("501111222333"),
            Format = ReleaseFormat.CD, FormatDisplay = "CD, Album", Genres = ["Electronic", "Ambient"],
            Media = [M(1, "CD", "1|Launch Window|6:12", "2|Perigee|5:40", "3|Satellite Hymn No. 1|7:03", "4|Ground Station|4:55", "5|Telemetry|6:30", "6|Satellite Hymn No. 2|8:11", "7|Re-entry|5:05", "8|Apogee|6:48", "9|Signal Lost|4:20", "10|Satellite Hymn No. 3|9:02", "11|Splashdown|3:44")],
            Runouts = [Runout("PLX CD 7 01 % NIMBUS", "Matrix")],
            BasePrice = 12m, Palette = ("#0B2A3A", "#3FBF8F"),
        },
        new()
        {
            Key = "kettle-lp", Title = "Kettle Pond", Artist = "Juniper Vale", Master = 9004, DiscogsId = 700401,
            MusicBrainzId = Guid.Parse("6a1d3c55-1f0e-4b7a-9a0c-0d1b2c3e4f05"),
            Year = 1971, Country = "UK", Label = "Hedgerow", CatalogNumber = "HDG 1003", Barcode = Ean("500000100301"),
            FormatDisplay = "Vinyl, LP, Album", Genres = ["Folk"],
            Media = [M(1, "LP", "A1|Kettle Pond|3:40", "A2|Bramble|2:58", "A3|Lantern Hill|4:12", "A4|Wren|3:05", "B1|Millrace|5:20", "B2|October Field|3:44", "B3|Hollow Oak|4:01", "B4|Home by Lamplight|4:30")],
            Runouts = [Runout("HDG-1003-A-1", "Side A, stamped"), Runout("HDG-1003-B-1", "Side B, stamped")],
            BasePrice = 45m, Palette = ("#2E3B1F", "#D9C27A"),
        },
        new()
        {
            Key = "kettle-second", Title = "Second Kettle", Artist = "Juniper Vale", Master = 9013, DiscogsId = 701301,
            Year = 1973, Country = "UK", Label = "Hedgerow", CatalogNumber = "HDG 1011", Barcode = Ean("500000101100"),
            FormatDisplay = "Vinyl, LP, Album", Genres = ["Folk"],
            Media = [M(1, "LP", "A1|Steam|3:30", "A2|Morning Frost|4:02", "A3|The Weir|3:51", "B1|Thatcher's Song|4:40", "B2|Moth|2:45", "B3|Slow Water|6:02")],
            Runouts = [Runout("HDG-1011-A-2", "Side A"), Runout("HDG-1011-B-1", "Side B")],
            BasePrice = 38m, Palette = ("#3A2E1F", "#E6A15C"),
        },
        new()
        {
            Key = "bluehours-61", Title = "Blue Hours", Artist = "Ada Brightwater Quartet", Master = 9005, DiscogsId = 700501,
            MusicBrainzId = Guid.Parse("6a1d3c55-1f0e-4b7a-9a0c-0d1b2c3e4f06"),
            Year = 1961, Country = "US", Label = "Nightjar", CatalogNumber = "NJ-1207", Barcode = Ean("000000120706"),
            FormatDisplay = "Vinyl, LP, Album, Mono", Notes = "Mono", Genres = ["Jazz"],
            Media = [M(1, "LP", "A1|Blue Hours|7:12", "A2|Tenement Waltz|5:48", "A3|Ada's Theme|6:30", "B1|Night Market|8:05", "B2|Soft Rain|6:20", "B3|Last Set|5:55")],
            Runouts = [Runout("NJ-1207-A VAN GELDER", "Side A, stamped"), Runout("NJ-1207-B VAN GELDER", "Side B, stamped")],
            BasePrice = 120m, Palette = ("#0E2A5C", "#75A9FF"),
        },
        new()
        {
            Key = "bluehours-15", Title = "Blue Hours", Artist = "Ada Brightwater Quartet", Master = 9005, DiscogsId = 700502,
            Year = 2015, Country = "Europe", Label = "Nightjar", CatalogNumber = "NJ-1207RE", Barcode = Ean("602547120712"),
            FormatDisplay = "Vinyl, LP, Album, Reissue, 180g", Notes = "Reissue, 180g", Genres = ["Jazz"],
            Media = [M(1, "LP", "A1|Blue Hours|7:12", "A2|Tenement Waltz|5:48", "A3|Ada's Theme|6:30", "B1|Night Market|8:05", "B2|Soft Rain|6:20", "B3|Last Set|5:55")],
            Runouts = [Runout("NJ1207RE-A1 OPTIMAL", "Side A, etched"), Runout("NJ1207RE-B1 OPTIMAL", "Side B, etched")],
            BasePrice = 24m, Palette = ("#0E2A5C", "#75A9FF"),
        },
        new()
        {
            Key = "dockside-lp", Title = "Dockside Radio", Artist = "The Night Ferries", Master = 9006, DiscogsId = 700601,
            MusicBrainzId = Guid.Parse("6a1d3c55-1f0e-4b7a-9a0c-0d1b2c3e4f07"),
            Year = 1983, Country = "UK", Label = "Pier Head", CatalogNumber = "PIER 9", Barcode = Ean("501111999901"),
            FormatDisplay = "Vinyl, LP, Album", Genres = ["Pop", "New Wave"],
            Media = [M(1, "LP", "A1|Dockside Radio|3:44", "A2|Container Love|3:12", "A3|Crane Song|4:01", "A4|Midnight Shift|3:35", "A5|Gantry|2:58", "B1|Ferryman|4:22", "B2|Tugboat Heart|3:19", "B3|Neon Quay|3:50", "B4|Low Tide|4:05", "B5|Call Sign|3:41")],
            Runouts = [Runout("PIER 9 A1 TOWNHOUSE", "Side A, etched"), Runout("PIER 9 B1 TOWNHOUSE", "Side B, etched")],
            BasePrice = 18m, Palette = ("#5A1C2E", "#F26D6D"),
        },
        new()
        {
            Key = "rustbelt-lp", Title = "Rust Belt Hymnal", Artist = "Copperline", Master = 9007, DiscogsId = 700701,
            Year = 2008, Country = "US", Label = "Ironwood", CatalogNumber = "IW-033", Barcode = Ean("880000033017"),
            FormatDisplay = "Vinyl, LP, Album", Genres = ["Rock", "Americana"],
            Media = [M(1, "LP", "A1|Foundry|4:15", "A2|Smokestack Psalm|3:58", "A3|Overtime|4:40", "A4|Scrap Metal Saints|3:22", "B1|Rust Belt Hymnal|5:30", "B2|Union Hall|4:11", "B3|Night Shift Lullaby|3:47", "B4|Furnace Light|4:52", "B5|Last Whistle|5:05")],
            Runouts = [Runout("IW-033-A RTI", "Side A"), Runout("IW-033-B RTI", "Side B")],
            BasePrice = 30m, Palette = ("#4A2A12", "#F2B45C"),
        },
        new()
        {
            Key = "monsoon-2lp", Title = "Monsoon Letters", Artist = "Saffron Tide", Master = 9008, DiscogsId = 700801,
            Year = 2019, Country = "UK", Label = "Brass Lantern", CatalogNumber = "BL2LP-08", Barcode = Ean("505000080811"),
            FormatDisplay = "2 × Vinyl, LP, Album", Genres = ["Jazz", "Funk / Soul"],
            Media =
            [
                M(1, "LP", "A1|First Rain|6:40", "A2|Letter from Kochi|7:15", "B1|Humid|5:58", "B2|Paper Boats|6:22"),
                M(2, "LP", "C1|Thunder Road Market|7:40", "C2|Ink|5:10", "D1|Monsoon Letters|9:12", "D2|Dry Season|6:05"),
            ],
            Runouts = [Runout("BL2LP-08-A1", "Side A"), Runout("BL2LP-08-B1", "Side B"), Runout("BL2LP-08-C1", "Side C"), Runout("BL2LP-08-D1", "Side D")],
            BasePrice = 36m, Palette = ("#5C3A0E", "#F2B45C"),
        },
        new()
        {
            Key = "papermoons-lp", Title = "Paper Moons", Artist = "Felix Marr", Master = 9009, DiscogsId = 700901,
            Year = 1975, Country = "US", Label = "Starling", CatalogNumber = "STR 4402", Barcode = Ean("075992440201"),
            FormatDisplay = "Vinyl, LP, Album", Genres = ["Pop", "Soul"],
            Media = [M(1, "LP", "A1|Paper Moons|3:55", "A2|Cinema Rain|4:10", "A3|Lucky Coin|3:20", "A4|Satin Avenue|4:30", "B1|Slow Dance Static|5:02", "B2|Marquee|3:41", "B3|Ballroom Ghost|4:18", "B4|Goodnight Neon|4:45", "B5|Encore|2:30")],
            Runouts = [Runout("STR-4402-A-1A", "Side A"), Runout("STR-4402-B-1A", "Side B")],
            BasePrice = 16m, Palette = ("#2A1C4A", "#F1F5FA"),
        },
        new()
        {
            Key = "thermal-cd", Title = "Thermal", Artist = "Glasshouse Ensemble", Master = 9010, DiscogsId = 701001,
            Year = 2001, Country = "Germany", Label = "Kältezone", CatalogNumber = "KZ 021", Barcode = Ean("400000021007"),
            Format = ReleaseFormat.CD, FormatDisplay = "CD, Album", Genres = ["Electronic", "Ambient"],
            Media = [M(1, "CD", "1|Convection|5:30", "2|Glass Lung|6:12", "3|Updraft|4:48", "4|Thermal|7:30", "5|Greenhouse|5:55", "6|Frost Line|6:40", "7|Radiant|4:20", "8|Heat Sink|5:05", "9|Dew Point|8:10")],
            BasePrice = 8m, Palette = ("#0F3A3A", "#3FD18B"),
        },
        new()
        {
            Key = "lateshift-lp", Title = "Late Shift", Artist = "The Quiet Rivals", Master = 9011, DiscogsId = 701101,
            Year = 1989, Country = "UK", Label = "Pier Head", CatalogNumber = "PIER 31", Barcode = Ean("501111999932"),
            FormatDisplay = "Vinyl, LP, Album", Genres = ["Rock", "Indie Rock"],
            Media = [M(1, "LP", "A1|Clock In|3:12", "A2|Vending Machine Heart|3:45", "A3|Break Room|4:02", "A4|Late Shift|4:30", "B1|Fluorescent|3:58", "B2|Car Park Romance|3:33", "B3|Clock Out|5:10")],
            Runouts = [Runout("PIER 31 A1 PORKY", "Side A, etched"), Runout("PIER 31 B1 PECKO", "Side B, etched")],
            BasePrice = 14m, Palette = ("#1F2A3A", "#9AA6B8"),
        },
        new()
        {
            Key = "chambres-lp", Title = "Chambres", Artist = "Odile Renard", Master = 9012, DiscogsId = 701201,
            Year = 1968, Country = "France", Label = "Disques Lune", CatalogNumber = "DL 33.118", Barcode = Ean("300000331181"),
            FormatDisplay = "Vinyl, LP, Album", Genres = ["Pop", "Chanson"],
            Media = [M(1, "LP", "A1|Chambre bleue|2:58", "A2|Le Facteur|3:10", "A3|Minuit rue Clef|3:35", "A4|Papillon|2:40", "B1|Chambre rouge|3:22", "B2|L'Escalier|3:48", "B3|Dimanche|2:55", "B4|Chambre blanche|4:05")],
            Runouts = [Runout("DL 33118 A 1Y", "Side A"), Runout("DL 33118 B 1Y", "Side B")],
            BasePrice = 55m, Palette = ("#5C0E1F", "#F1F5FA"),
        },
    ];

    public static FixturePressing? ByKey(string key) => Pressings.FirstOrDefault(p => p.Key == key);
    public static FixturePressing? ByDiscogsId(int id) => Pressings.FirstOrDefault(p => p.DiscogsId == id);
    public static FixturePressing? ByMusicBrainzId(Guid id) => Pressings.FirstOrDefault(p => p.MusicBrainzId == id);

    public static ReleaseCandidate Candidate(FixturePressing p, LookupSource source) => new()
    {
        Source = source,
        SourceId = source == LookupSource.Discogs ? p.DiscogsId.ToString(CultureInfo.InvariantCulture) : p.MusicBrainzId!.Value.ToString(),
        Title = p.Title,
        ArtistDisplay = p.Artist,
        LabelName = p.Label,
        CatalogNumber = p.CatalogNumber,
        FormatDisplay = p.FormatDisplay,
        Format = p.Format,
        MediaType = p.MediaType,
        Country = p.Country,
        Year = p.Year,
        Barcode = p.Barcode,
        ThumbnailUrl = CoverUrl(p, thumb: true),
        GroupId = p.GroupId,
        MediumCount = p.Media.Length,
    };

    public static ReleaseDetails Details(FixturePressing p, LookupSource source) => new()
    {
        Summary = Candidate(p, source),
        Artists = [new ArtistCredit(p.Artist, null, null, 50_000 + p.Master)],
        Genres = p.Genres,
        // MusicBrainz doesn't carry runouts; Discogs does.
        Identifiers = source == LookupSource.Discogs
            ? [new IdentifierInfo(IdentifierType.Barcode, p.Barcode, null), .. p.Runouts]
            : [new IdentifierInfo(IdentifierType.Barcode, p.Barcode, null)],
        Media = p.Media,
        Notes = p.Notes,
        CoverThumbnailUrl = CoverUrl(p, thumb: true),
        CoverLargeUrl = CoverUrl(p, thumb: false),
        DiscogsReleaseId = p.DiscogsId,
        MusicBrainzReleaseId = p.MusicBrainzId,
    };
}
