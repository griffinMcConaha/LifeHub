using System.Net;
using System.Text;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Infrastructure.MediaVault.External;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.External;

/// <summary>Response shapes trimmed from the TMDB API v3 reference; the titles are fictional.</summary>
public sealed class TmdbClientTests
{
    private const string Search = """
        { "results": [
            { "id": 101, "media_type": "movie", "title": "Harbor Lights", "release_date": "2019-05-02", "poster_path": "/a.jpg" },
            { "id": 7, "media_type": "person", "name": "Someone" },
            { "id": 202, "media_type": "tv", "name": "Night Shift", "first_air_date": "2021-09-10" } ] }
        """;

    private const string Movie = """
        { "id": 101, "title": "Harbor Lights", "release_date": "2019-05-02", "runtime": 118, "poster_path": "/a.jpg",
          "genres": [ { "name": "Drama" }, { "name": "Mystery" } ], "production_companies": [ { "name": "Lantern Films" } ],
          "overview": "A lighthouse keeper finds a map.",
          "credits": { "crew": [ { "job": "Director", "name": "Ada Brightwater" }, { "job": "Writer", "name": "X" } ] } }
        """;

    private const string Tv = """
        { "id": 202, "name": "Night Shift", "first_air_date": "2021-09-10", "number_of_seasons": 3, "poster_path": null,
          "created_by": [ { "name": "Mira Okafor" } ], "networks": [ { "name": "Channel 9" } ], "origin_country": ["GB"] }
        """;

    private readonly StubHttp _http = new StubHttp()
        .Respond(u => u.AbsolutePath.EndsWith("/search/multi", StringComparison.Ordinal), () => Json(Search))
        .Respond(u => u.AbsolutePath.EndsWith("/movie/101", StringComparison.Ordinal), () => Json(Movie))
        .Respond(u => u.AbsolutePath.EndsWith("/tv/202", StringComparison.Ordinal), () => Json(Tv));

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private TmdbClient Client(string? token = "test-token") =>
        new(_http.Client(TmdbClient.BaseUrl), new MemoryCache(new MemoryCacheOptions()), Options.Create(new TmdbOptions { Token = token }));

    [Fact]
    public async Task Text_search_lists_films_and_series_but_not_people()
    {
        var found = await Client().SearchAsync(new LookupQuery(LookupKind.Text, "harbor"), default);

        Assert.Equal(["movie:101", "tv:202"], found.Select(c => c.SourceId));
        Assert.All(found, c => Assert.Equal(MediaType.Movie, c.MediaType));
        Assert.Equal("Bearer", _http.Requests[0].Headers.Authorization?.Scheme);
    }

    [Fact]
    public async Task A_film_is_credited_to_its_director_with_a_poster()
    {
        var d = await Client().GetDetailsAsync("movie:101", default);

        Assert.NotNull(d);
        Assert.Equal("Ada Brightwater", d.Summary.ArtistDisplay);
        Assert.Equal("Lantern Films", d.Summary.LabelName);
        Assert.Equal("Film, 118 min", d.Summary.FormatDisplay);
        Assert.Equal(2019, d.Summary.Year);
        Assert.Equal(["Drama", "Mystery"], d.Genres);
        Assert.Equal(new Uri("https://image.tmdb.org/t/p/w780/a.jpg"), d.CoverLargeUrl);
        Assert.True(HttpImageFetcher.IsAllowed(d.CoverLargeUrl!));
    }

    [Fact]
    public async Task A_series_is_credited_to_its_creator()
    {
        var d = await Client().GetDetailsAsync("tv:202", default);

        Assert.NotNull(d);
        Assert.Equal("Mira Okafor", d.Summary.ArtistDisplay);
        Assert.Equal("TV series, 3 seasons", d.Summary.FormatDisplay);
        Assert.Null(d.CoverLargeUrl);
    }

    [Fact]
    public async Task Without_a_token_or_for_a_barcode_nothing_is_sent()
    {
        Assert.False(Client(token: " ").IsAvailable);
        Assert.Empty(await Client(token: null).SearchAsync(new LookupQuery(LookupKind.Text, "harbor"), default));
        Assert.Empty(await Client().SearchAsync(new LookupQuery(LookupKind.Barcode, "634904032418"), default));
        Assert.Empty(_http.Requests);
    }
}
