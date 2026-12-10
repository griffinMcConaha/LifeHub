using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Photos;

namespace LifeHub.Tests.Core.MediaVault;

public sealed class PhotoSearchTests
{
    private static ReadValue V(string text, double confidence = ReadValue.High) => new(text, confidence);

    private static ReleaseCandidate C(string id, string title, string artist, string? label = null, string? catno = null, string? barcode = null) => new()
    {
        Source = LookupSource.Discogs, SourceId = id, Title = title, ArtistDisplay = artist, LabelName = label, CatalogNumber = catno, Barcode = barcode,
    };

    [Theory]
    [InlineData("5012345678900", "5012345678900")]
    [InlineData("5 012345 678900", "5012345678900")]
    [InlineData("036000291452", "036000291452")] // UPC-A
    [InlineData("5012345678901", null)]          // one digit off: check digit fails
    [InlineData("501234567890O", null)]          // a letter O read for a zero
    [InlineData("12345", null)]
    [InlineData("", null)]
    public void Barcodes_are_cleaned_and_check_digit_tested(string text, string? expected) =>
        Assert.Equal(expected, Barcodes.Clean(text));

    [Fact]
    public void A_UPC_A_and_its_EAN_13_form_are_the_same_barcode()
    {
        Assert.True(Barcodes.Same("075678441001", "0075678441001"));
        Assert.True(Barcodes.Same("0075678441001", "075678441001"));
        Assert.False(Barcodes.Same("075678441001", "5012345678900"));
        Assert.False(Barcodes.Same(null, "5012345678900"));
    }

    [Fact]
    public void Searches_go_from_most_to_least_precise()
    {
        var plan = PhotoSearch.Plan(new PhotoReading
        {
            Artist = V("The Lantern Choir"), Title = V("Harbour Lights"),
            CatalogNumber = V("TWLP 201", ReadValue.Medium), Barcode = V("5012345678900", ReadValue.Medium),
        });

        Assert.Equal([LookupKind.Barcode, LookupKind.CatalogNumber, LookupKind.Text], plan.Select(p => p.Query.Kind));
        Assert.Equal("The Lantern Choir Harbour Lights", plan[2].Query.Value);
        Assert.Equal("artist and title", plan[2].From);
    }

    [Fact]
    public void Unsure_or_invalid_values_are_not_searched_on_their_own()
    {
        var plan = PhotoSearch.Plan(new PhotoReading
        {
            CatalogNumber = V("TWLP 2O1", ReadValue.Low),
            Barcode = V("5012345678901"),
            Title = V("Harbour Lights"),
        });

        var only = Assert.Single(plan);
        Assert.Equal(new LookupQuery(LookupKind.Text, "Harbour Lights"), only.Query);
        Assert.Equal("title", only.From);
    }

    [Fact]
    public void An_empty_reading_plans_no_search() => Assert.Empty(PhotoSearch.Plan(PhotoReading.Empty));

    [Fact]
    public void Candidates_that_agree_on_more_printed_details_rank_higher()
    {
        var reading = new PhotoReading { Title = V("Harbour Lights"), Label = V("Tidewater"), CatalogNumber = V("twlp-201") };
        var us = C("1", "Harbour Lights", "The Lantern Choir", "Lantern North", "LNC-4410");
        var uk = C("2", "Harbour Lights", "The Lantern Choir", "Tidewater Records", "TWLP 201");

        var ranked = PhotoSearch.Rank([us, uk], reading);

        Assert.Equal("2", ranked[0].Candidate.SourceId);
        Assert.Equal(["catalog number", "label", "title"], ranked[0].Agrees);
        Assert.True(ranked[0].PinsPressing);
        Assert.Equal(["title"], ranked[1].Agrees);
        Assert.False(ranked[1].PinsPressing);
    }

    [Fact]
    public void Ties_keep_the_search_order()
    {
        var ranked = PhotoSearch.Rank([C("1", "A", "X"), C("2", "B", "Y")], PhotoReading.Empty);
        Assert.Equal(["1", "2"], ranked.Select(r => r.Candidate.SourceId));
    }

    [Theory]
    [InlineData("Lantern Choir", "The Lantern Choir", true)]
    [InlineData("BJORK", "Björk", true)]
    [InlineData("Salt and Static", "Salt & Static", true)]
    [InlineData("Low", "Low Orbit", false)] // too short to count as contained
    [InlineData("Harbour", "Paper Moons", false)]
    public void Names_match_loosely(string read, string listed, bool expected) =>
        Assert.Equal(expected, PhotoSearch.Loosely(read, listed));

    [Fact]
    public void Merging_keeps_the_surer_value_and_joins_runout_sides()
    {
        var sleeve = new PhotoReading
        {
            Title = V("Harbour Lights", ReadValue.High), CatalogNumber = V("TWLP 2O1", ReadValue.Low),
            Runouts = [new RunoutSideReading("A", "ST-A", ReadValue.Low)], ReadBy = "model",
        };
        var label = new PhotoReading
        {
            CatalogNumber = V("TWLP 201", ReadValue.High), Label = V("Tidewater"),
            Runouts = [new RunoutSideReading("A", "ST-A-791234", ReadValue.High), new RunoutSideReading("B", "ST-B", ReadValue.Medium)],
            ReadBy = "model",
        };

        var merged = PhotoReading.Merge(sleeve, label);

        Assert.Equal("Harbour Lights", merged.Title?.Text);
        Assert.Equal("TWLP 201", merged.CatalogNumber?.Text);
        Assert.Equal("Tidewater", merged.Label?.Text);
        Assert.Equal(["ST-A-791234", "ST-B"], merged.Runouts.Select(r => r.Text));
        Assert.Equal("model", merged.ReadBy);
    }

    [Fact]
    public void A_device_barcode_is_exact()
    {
        var reading = PhotoReading.FromDeviceBarcode("5012345678900");
        Assert.Equal(ReadValue.Exact, reading.Barcode?.Confidence);
        Assert.Equal("barcode on this device", reading.ReadBy);
    }

    [Fact]
    public void Describe_lists_what_was_read()
    {
        var text = PhotoSearch.Describe(new PhotoReading { Artist = V("The Lantern Choir"), CatalogNumber = V("TWLP 201"), Barcode = V("5012345678900") });
        Assert.Equal("The Lantern Choir, TWLP 201, barcode 5012345678900", text);
    }
}
