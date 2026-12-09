using System.Diagnostics;
using System.Net;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Storage;
using LifeHub.Infrastructure.MediaVault.External;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LifeHub.Tests.Infrastructure.External;

public sealed class HttpImageFetcherTests
{
    private static HttpResponseMessage Image(int bytes = 10, string type = "image/jpeg") =>
        new(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[bytes]) { Headers = { ContentType = new(type) } } };

    private static HttpResponseMessage Redirect(string to) =>
        new(HttpStatusCode.TemporaryRedirect) { Headers = { Location = new Uri(to) } };

    [Theory]
    [InlineData("https://coverartarchive.org/release/x/front-500", true)]
    [InlineData("https://ia800906.us.archive.org/x.jpg", true)]
    [InlineData("https://i.discogs.com/a.jpg", true)]
    [InlineData("http://coverartarchive.org/release/x/front-500", false)]
    [InlineData("https://coverartarchive.org:8443/x", false)]
    [InlineData("https://evilarchive.org/x.jpg", false)]
    [InlineData("https://169.254.169.254/latest/meta-data", false)]
    [InlineData("https://localhost/x.jpg", false)]
    public void Only_https_on_known_image_hosts_is_allowed(string url, bool allowed) =>
        Assert.Equal(allowed, HttpImageFetcher.IsAllowed(new Uri(url)));

    [Fact]
    public async Task Redirects_to_archive_org_are_followed()
    {
        var http = new StubHttp()
            .Respond(u => u.Host == "coverartarchive.org", () => Redirect("https://archive.org/download/mbid-x/front.jpg"))
            .Respond(u => u.Host == "archive.org", () => Redirect("https://ia800906.us.archive.org/1/items/mbid-x/front.jpg"))
            .Respond(u => u.Host.EndsWith(".archive.org", StringComparison.Ordinal), () => Image(1234));

        var image = await new HttpImageFetcher(new HttpClient(http)).FetchAsync(new Uri("https://coverartarchive.org/release/x/front-500"), default);

        Assert.NotNull(image);
        Assert.Equal(1234, image.Bytes.Length);
        Assert.Equal(3, http.Requests.Count);
    }

    [Fact]
    public async Task A_redirect_to_an_internal_address_is_not_followed()
    {
        var http = new StubHttp()
            .Respond(u => u.Host == "coverartarchive.org", () => Redirect("http://169.254.169.254/latest/meta-data"));

        Assert.Null(await new HttpImageFetcher(new HttpClient(http)).FetchAsync(new Uri("https://coverartarchive.org/release/x/front-500"), default));
        Assert.Single(http.Requests);
    }

    [Fact]
    public async Task Non_images_and_oversized_files_are_refused()
    {
        var html = new StubHttp().Respond(_ => true, () => Image(type: "text/html"));
        var huge = new StubHttp().Respond(_ => true, () => Image(bytes: (int)HttpImageFetcher.MaxBytes + 1));
        var url = new Uri("https://i.discogs.com/a.jpg");

        Assert.Null(await new HttpImageFetcher(new HttpClient(html)).FetchAsync(url, default));
        Assert.Null(await new HttpImageFetcher(new HttpClient(huge)).FetchAsync(url, default));
    }
}

public sealed class RateGateTests
{
    [Fact]
    public async Task Requests_are_spaced_by_the_interval()
    {
        using var gate = new RateGate(TimeSpan.FromMilliseconds(120), TimeProvider.System);
        var watch = Stopwatch.StartNew();

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => gate.WaitAsync(default)));

        // The first goes at once; three more wait 120 ms each.
        Assert.True(watch.ElapsedMilliseconds >= 340, $"took {watch.ElapsedMilliseconds} ms");
    }
}

public sealed class RealClientRegistrationTests
{
    private static ServiceProvider Build(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection().AddSingleton(TimeProvider.System).AddLogging();
        services.AddRealMetadataClients(configuration);
        return services.BuildServiceProvider();
    }

    [Fact]
    public void The_discogs_token_goes_only_to_discogs_and_musicbrainz_gets_a_contact()
    {
        using var sp = Build(new() { ["Discogs:Token"] = "secret-fixture", ["MusicBrainz:ContactEmail"] = "owner@example.org" });
        var factory = sp.GetRequiredService<IHttpClientFactory>();

        var discogs = factory.CreateClient("discogs");
        Assert.Equal("Discogs token=secret-fixture", discogs.DefaultRequestHeaders.Authorization!.ToString());
        Assert.Null(factory.CreateClient("musicbrainz").DefaultRequestHeaders.Authorization);
        Assert.Null(factory.CreateClient("cover-images").DefaultRequestHeaders.Authorization);
        Assert.Contains("owner@example.org", factory.CreateClient("musicbrainz").DefaultRequestHeaders.UserAgent.ToString());

        Assert.True(sp.GetRequiredService<IDiscogsClient>().IsAvailable);
        Assert.IsType<HttpImageFetcher>(sp.GetRequiredService<IImageFetcher>());
        Assert.Same(sp.GetRequiredService<IMusicBrainzClient>(), sp.GetRequiredService<IMusicBrainzClient>());
    }

    [Fact]
    public void Without_a_token_discogs_is_unavailable_and_sends_no_auth_header()
    {
        using var sp = Build([]);

        Assert.False(sp.GetRequiredService<IDiscogsClient>().IsAvailable);
        Assert.Null(sp.GetRequiredService<IHttpClientFactory>().CreateClient("discogs").DefaultRequestHeaders.Authorization);
    }
}
