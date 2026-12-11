using System.Net;
using System.Text;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Infrastructure.MediaVault.External;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Caching.Memory;

namespace LifeHub.Tests.Infrastructure.External;

/// <summary>Response shapes trimmed from the Open Library Books and Search APIs; the book is fictional.</summary>
public sealed class OpenLibraryClientTests
{
    private const string Isbn13 = "9780306406157";

    private const string BooksData = """
        { "ISBN:9780306406157": {
            "key": "/books/OL1234567M",
            "title": "The Lantern Atlas", "subtitle": "A Field Guide",
            "authors": [ { "url": "x", "name": "Mira Okafor" }, { "url": "y", "name": "Ada Brightwater" } ],
            "publishers": [ { "name": "Harbor Press" } ],
            "publish_date": "March 4, 2011",
            "number_of_pages": 312,
            "identifiers": { "isbn_13": ["9780306406157"], "isbn_10": ["0306406152"] },
            "subjects": [ { "name": "maps" }, { "name": "travel" } ],
            "cover": { "small": "https://covers.openlibrary.org/b/id/1-S.jpg", "medium": "https://covers.openlibrary.org/b/id/1-M.jpg", "large": "https://covers.openlibrary.org/b/id/1-L.jpg" } } }
        """;

    private const string Edition = """{ "key": "/books/OL1234567M", "works": [ { "key": "/works/OL99W" } ] }""";

    private const string Search = """
        { "docs": [
            { "key": "/works/OL99W", "title": "The Lantern Atlas", "author_name": ["Mira Okafor"], "first_publish_year": 2011, "cover_edition_key": "OL1234567M", "publisher": ["Harbor Press"] },
            { "key": "/works/OL5W", "title": "No editions" } ] }
        """;

    private readonly StubHttp _http = new StubHttp()
        .Respond(u => u.AbsolutePath == "/api/books", () => Json(BooksData))
        .Respond(u => u.AbsolutePath == "/books/OL1234567M.json", () => Json(Edition))
        .Respond(u => u.AbsolutePath == "/search.json", () => Json(Search));

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private OpenLibraryClient Client() => new(_http.Client(OpenLibraryClient.BaseUrl), new MemoryCache(new MemoryCacheOptions()));

    [Theory]
    [InlineData("9780306406157", "9780306406157")]
    [InlineData("978-0-306-40615-7", "9780306406157")]
    [InlineData("0-306-40615-2", "0306406152")]
    [InlineData("9780306406158", null)]   // bad check digit
    [InlineData("634904032418", null)]    // a record's UPC
    [InlineData("XLLP324", null)]
    public void Isbns_are_checked(string input, string? expected) => Assert.Equal(expected, Isbn.Normalize(input));

    [Fact]
    public async Task A_book_barcode_finds_the_edition_with_its_work()
    {
        var found = await Client().SearchAsync(new LookupQuery(LookupKind.Barcode, Isbn13), default);

        var c = Assert.Single(found);
        Assert.Equal("OLID:OL1234567M", c.SourceId);
        Assert.Equal("The Lantern Atlas: A Field Guide", c.Title);
        Assert.Equal("Mira Okafor, Ada Brightwater", c.ArtistDisplay);
        Assert.Equal(MediaType.Book, c.MediaType);
        Assert.Equal("Harbor Press", c.LabelName);
        Assert.Equal(2011, c.Year);
        Assert.Equal("ol-work:OL99W", c.GroupId);
        Assert.Equal("Book, 312 pages", c.FormatDisplay);
    }

    [Fact]
    public async Task Details_carry_isbns_cover_and_subjects()
    {
        var d = await Client().GetDetailsAsync("ISBN:" + Isbn13, default);

        Assert.NotNull(d);
        Assert.Equal(Isbn13, d.Summary.Barcode);
        Assert.Contains(d.Identifiers, i => i.Value == "0306406152");
        Assert.Equal(new Uri("https://covers.openlibrary.org/b/id/1-L.jpg"), d.CoverLargeUrl);
        Assert.Equal(["Maps", "Travel"], d.Genres);
        Assert.Equal(2, d.Artists.Count);
    }

    [Fact]
    public async Task A_record_barcode_or_catalog_number_is_not_sent()
    {
        Assert.Empty(await Client().SearchAsync(new LookupQuery(LookupKind.Barcode, "634904032418"), default));
        Assert.Empty(await Client().SearchAsync(new LookupQuery(LookupKind.CatalogNumber, "XLLP324"), default));
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task Text_search_lists_works_that_have_an_edition()
    {
        var found = await Client().SearchAsync(new LookupQuery(LookupKind.Text, "lantern atlas"), default);

        var c = Assert.Single(found);
        Assert.Equal("OLID:OL1234567M", c.SourceId);
        Assert.Equal("ol-work:OL99W", c.GroupId);
    }

    [Fact]
    public void Open_library_covers_may_be_downloaded() =>
        Assert.True(HttpImageFetcher.IsAllowed(new Uri("https://covers.openlibrary.org/b/id/1-L.jpg")));

    [Theory]
    [InlineData("Open Library Staff Picks", true)]
    [InlineData("Accessible book", true)]
    [InlineData("Protected DAISY", true)]
    [InlineData("nyt:hardcover-fiction=2014-05-04", true)]
    [InlineData("Animals", false)]
    [InlineData("Science fiction", false)]
    public void Catalog_housekeeping_subjects_are_not_genres(string subject, bool tag) =>
        Assert.Equal(tag, OpenLibraryClient.IsCatalogTag(subject));
}
