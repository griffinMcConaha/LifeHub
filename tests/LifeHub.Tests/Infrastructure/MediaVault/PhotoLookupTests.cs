using System.Net;
using System.Text;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Photos;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Core.MediaVault.Storage;
using LifeHub.Infrastructure.MediaVault.External.Fakes;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Infrastructure.MediaVault.Lookup;
using LifeHub.Infrastructure.MediaVault.Photos;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;

namespace LifeHub.Tests.Infrastructure.MediaVault;

public sealed class PhotoLookupTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly LookupCoordinator _coordinator;

    public PhotoLookupTests()
    {
        var writer = new LibraryWriter(_db, new InMemoryStorage(), new StubImageFetcher(), new FixedClock(new DateTime(2026, 12, 10)), NullLogger<LibraryWriter>.Instance);
        _coordinator = new LookupCoordinator([new FakeMusicBrainzClient(TimeSpan.Zero), new FakeDiscogsClient(TimeSpan.Zero)], writer, NullLogger<LookupCoordinator>.Instance);
    }

    public void Dispose() => _db.Dispose();

    public static StoredImage Photo(string fixture) => new(Encoding.ASCII.GetBytes("\xFF\xD8 jpeg " + FakeRecordPhotoReader.Marker + fixture + " end"), "image/jpeg");

    [Fact]
    public async Task A_barcode_read_on_the_device_is_searched_without_the_model()
    {
        var reader = new CountingReader(new FakeRecordPhotoReader(TimeSpan.Zero));
        var result = await new PhotoLookup(_coordinator, reader)
            .FindAsync([new SnapPhoto(Photo("harbour-us79"), "5012345678900")], _ => { });

        Assert.Equal(0, reader.Calls);
        Assert.False(result.ModelUsed);
        Assert.Single(result.Tried);
        Assert.NotEmpty(result.Matches);
        Assert.All(result.Ranking.Take(2), r => Assert.Contains("barcode", r.Agrees));
        Assert.Equal(LookupKind.Barcode, result.BestQuery?.Kind);
    }

    [Fact]
    public async Task Without_a_barcode_the_model_reads_the_photo_and_the_best_match_comes_first()
    {
        var reader = new CountingReader(new FakeRecordPhotoReader(TimeSpan.Zero));
        var phases = new List<PhotoPhase>();
        var result = await new PhotoLookup(_coordinator, reader)
            .FindAsync([new SnapPhoto(Photo("harbour-us79"), null, PhotoSubject.BackSleeve)], p => phases.Add(p.Phase));

        Assert.Equal(1, reader.Calls);
        Assert.True(result.ModelUsed);
        Assert.False(result.ModelFailed);
        Assert.Equal("LNC-4410", result.Matches[0].Candidate.CatalogNumber);
        Assert.True(result.Ranking[0].PinsPressing);
        Assert.Equal(PhotoPhase.Reading, phases[0]);
        Assert.Equal(PhotoPhase.Done, phases[^1]);
    }

    [Fact]
    public async Task Once_a_pressing_is_pinned_the_vaguer_searches_are_skipped()
    {
        var result = await new PhotoLookup(_coordinator, new FakeRecordPhotoReader(TimeSpan.Zero))
            .FindAsync([new SnapPhoto(Photo("kettle-lp"), null)], _ => { });

        Assert.Equal([LookupKind.Barcode], result.Tried.Select(t => t.Query.Kind));
    }

    [Fact]
    public async Task Two_photos_are_read_and_merged()
    {
        var reader = new CountingReader(new FakeRecordPhotoReader(TimeSpan.Zero));
        var result = await new PhotoLookup(_coordinator, reader)
            .FindAsync([new SnapPhoto(Photo("none"), null), new SnapPhoto(Photo("salt-lp"), null, PhotoSubject.Label)], _ => { });

        Assert.Equal(2, reader.Calls);
        Assert.Equal("Salt & Static", result.Reading.Title?.Text);
        Assert.Equal("CSKY 014", result.Matches[0].Candidate.CatalogNumber);
    }

    [Fact]
    public async Task When_the_model_fails_the_result_says_so_and_nothing_is_searched()
    {
        var result = await new PhotoLookup(_coordinator, new BrokenReader())
            .FindAsync([new SnapPhoto(Photo("harbour-uk79"), null)], _ => { });

        Assert.True(result.ModelFailed);
        Assert.Empty(result.Tried);
        Assert.Empty(result.Matches);
    }

    [Fact]
    public async Task With_no_reader_set_up_only_the_device_barcode_counts()
    {
        var reader = new OffReader();
        var none = await new PhotoLookup(_coordinator, reader).FindAsync([new SnapPhoto(Photo("harbour-uk79"), null)], _ => { });
        Assert.Empty(none.Tried);
        Assert.False(none.ModelUsed);

        var byBarcode = await new PhotoLookup(_coordinator, reader).FindAsync([new SnapPhoto(Photo("x"), "5012345678900")], _ => { });
        Assert.NotEmpty(byBarcode.Matches);
    }

    [Fact]
    public async Task A_corrected_reading_can_be_searched_again()
    {
        var reading = new PhotoReading { Artist = new ReadValue("Juniper Vale", ReadValue.High), Title = new ReadValue("Kettle Pond", ReadValue.High) };
        var result = await new PhotoLookup(_coordinator, new OffReader()).SearchAsync(reading, _ => { });

        Assert.Equal(LookupKind.Text, Assert.Single(result.Tried).Query.Kind);
        Assert.Equal("Kettle Pond", result.Matches[0].Candidate.Title);
    }

    [Fact]
    public async Task The_fake_reader_reads_runouts_by_side()
    {
        var runouts = await new PhotoLookup(_coordinator, new FakeRecordPhotoReader(TimeSpan.Zero)).ReadRunoutAsync(Photo("salt-lp"));
        Assert.NotNull(runouts);
        Assert.Equal(["A", "B"], runouts.Select(r => r.Side));
        Assert.Equal("CSKY 014 A1 · PRC-W", runouts[0].Text);
    }

    private sealed class CountingReader(IRecordPhotoReader inner) : IRecordPhotoReader
    {
        public int Calls { get; private set; }
        public PhotoReaderState State => inner.State;
        public string Name => inner.Name;
        public Task<PhotoReading?> ReadAsync(StoredImage photo, PhotoSubject hint, CancellationToken cancellationToken)
        {
            Calls++;
            return inner.ReadAsync(photo, hint, cancellationToken);
        }
    }

    private sealed class BrokenReader : IRecordPhotoReader
    {
        public PhotoReaderState State => PhotoReaderState.Ready;
        public string Name => "broken";
        public Task<PhotoReading?> ReadAsync(StoredImage photo, PhotoSubject hint, CancellationToken cancellationToken) => Task.FromResult<PhotoReading?>(null);
    }

    private sealed class OffReader : IRecordPhotoReader
    {
        public PhotoReaderState State => PhotoReaderState.Off;
        public string Name => "off";
        public Task<PhotoReading?> ReadAsync(StoredImage photo, PhotoSubject hint, CancellationToken cancellationToken) => throw new InvalidOperationException("Not set up");
    }
}

public sealed class OllamaPhotoReaderTests
{
    private const string Good = """
        {"subject":"back_sleeve",
         "artist":{"text":"The Lantern Choir","confidence":"high"},
         "title":{"text":"Harbour   Lights","confidence":"high"},
         "label":{"text":"Tidewater Records","confidence":"medium"},
         "catalog_number":{"text":"TWLP 201","confidence":"medium"},
         "barcode":{"text":"5 012345 678900","confidence":"high"},
         "format":["LP","Stereo","LP"],
         "runout":[]}
        """;

    [Fact]
    public void A_good_answer_becomes_a_reading()
    {
        var r = OllamaPhotoReader.Read(Good, "qwen3-vl:2b-instruct");
        Assert.NotNull(r);
        Assert.Equal(PhotoSubject.BackSleeve, r.Subject);
        Assert.Equal("Harbour Lights", r.Title?.Text);
        Assert.Equal(ReadValue.Medium, r.Label?.Confidence);
        Assert.Equal("5012345678900", r.Barcode?.Text);
        Assert.Equal(["LP", "Stereo"], r.FormatHints);
        Assert.Equal("qwen3-vl:2b-instruct", r.ReadBy);
    }

    [Fact]
    public void A_misread_barcode_and_placeholder_text_are_dropped()
    {
        var r = OllamaPhotoReader.Read("""
            {"subject":"label","artist":{"text":"unknown","confidence":"low"},"title":{"text":"N/A","confidence":"low"},
             "label":{"text":"","confidence":"low"},"catalog_number":{"text":"TWLP 201","confidence":"maybe"},
             "barcode":{"text":"5012345678901","confidence":"high"},"format":[],"runout":[]}
            """, "m");
        Assert.NotNull(r);
        Assert.Null(r.Artist);
        Assert.Null(r.Title);
        Assert.Null(r.Label);
        Assert.Null(r.Barcode);
        Assert.Equal(ReadValue.Low, r.CatalogNumber?.Confidence);
    }

    [Fact]
    public void Runout_sides_are_normalised_and_odd_ones_dropped()
    {
        var r = OllamaPhotoReader.Read("""
            {"subject":"runout","artist":{"text":"","confidence":"low"},"title":{"text":"","confidence":"low"},"label":{"text":"","confidence":"low"},
             "catalog_number":{"text":"","confidence":"low"},"barcode":{"text":"","confidence":"low"},"format":[],
             "runout":[{"side":"Side 2","text":"ST-B-791235-B1","confidence":"medium"},{"side":"a","text":"ST-A-791234-A1 STERLING","confidence":"high"},
                       {"side":"Z","text":"???","confidence":"low"},{"side":"A","text":"duplicate","confidence":"low"}]}
            """, "m");
        Assert.NotNull(r);
        Assert.Equal(PhotoSubject.Runout, r.Subject);
        Assert.Equal(["A", "B"], r.Runouts.Select(x => x.Side));
        Assert.Equal("ST-A-791234-A1 STERLING", r.Runouts[0].Text);
    }

    [Fact]
    public void Plain_fields_are_read_and_unsure_ones_count_for_less()
    {
        // The model's answer to the leaner request, for the Endless Summer back sleeve.
        var r = OllamaPhotoReader.Read("""
            {"subject":"back_sleeve","artist":"THE BEACH BOYS","title":"ENDLESS SUMMER","label":"Capitol Records",
             "catalog_number":"SVBB-11307","barcode":"","format":["Stereo"],"runout":"","unsure":["catalog_number"]}
            """, "m");
        Assert.NotNull(r);
        Assert.Equal(PhotoSubject.BackSleeve, r.Subject);
        Assert.Equal(new ReadValue("THE BEACH BOYS", ReadValue.High), r.Artist);
        Assert.Equal(new ReadValue("SVBB-11307", ReadValue.Medium), r.CatalogNumber);
        Assert.True(r.CatalogNumber!.Confidence >= PhotoSearch.SearchConfidence); // unsure is still searched with
        Assert.Null(r.Barcode);
        Assert.Equal(["Stereo"], r.FormatHints);
        Assert.Empty(r.Runouts);
    }

    [Fact]
    public void An_unsure_list_that_names_empty_fields_is_ignored()
    {
        // Seen live: every field named unsure, the empty ones included.
        var r = OllamaPhotoReader.Read("""
            {"subject":"front_cover","artist":"The Beach Boys","title":"Endless Summer","label":"Capitol Records","catalog_number":"SVBB-11307",
             "barcode":"","format":["Stereo"],"runout":"","unsure":["artist","title","label","catalog_number","barcode","runout"]}
            """, "m");
        Assert.Equal(ReadValue.High, r!.CatalogNumber!.Confidence);
        Assert.Equal(ReadValue.High, r.Artist!.Confidence);
    }

    [Fact]
    public void A_runout_only_answer_is_one_side_of_a_runout_photo()
    {
        var sure = OllamaPhotoReader.Read("""{"runout":"SVBB-1-11307 G24 -K- MASTERED BY CAPITOL","unsure":false}""", "m");
        Assert.NotNull(sure);
        Assert.Equal(PhotoSubject.Runout, sure.Subject);
        var side = Assert.Single(sure.Runouts);
        Assert.Equal(new RunoutSideReading("A", "SVBB-1-11307 G24 -K- MASTERED BY CAPITOL", ReadValue.High), side);

        var unsure = OllamaPhotoReader.Read("""{"runout":"SVB-1-11307 G24","unsure":true}""", "m");
        Assert.Equal(ReadValue.Medium, Assert.Single(unsure!.Runouts).Confidence);

        Assert.Empty(OllamaPhotoReader.Read("""{"runout":"","unsure":true}""", "m")!.Runouts);
    }

    [Fact]
    public void A_runout_photo_split_into_pieces_is_put_back_as_one_side()
    {
        // Seen live: one etching came back as three "sides".
        var joined = Assert.Single(PhotoLookup.OneSide(
        [
            new RunoutSideReading("A", "SVBB-1-11307 G24", ReadValue.High),
            new RunoutSideReading("B", "K", ReadValue.Medium),
            new RunoutSideReading("C", "MASTERED BY", ReadValue.High),
        ]));
        Assert.Equal("A", joined.Side);
        Assert.Equal("SVBB-1-11307 G24 K MASTERED BY", joined.Text);
        Assert.Equal(ReadValue.Medium, joined.Confidence);
        Assert.Equal(RunoutMatchLevel.Close, RunoutMatcher.Compare(joined.Text, "SVBB-1-11307 G24 -K- MASTERED BY CAPITOL"));
        Assert.Empty(PhotoLookup.OneSide([]));
    }

    [Fact]
    public void One_side_copied_into_another_is_kept_once()
    {
        // Seen live: a photo of side 1 came back as the same etching for sides A and B.
        var r = OllamaPhotoReader.Read("""
            {"subject":"runout","artist":{"text":"","confidence":"low"},"title":{"text":"","confidence":"low"},"label":{"text":"","confidence":"low"},
             "catalog_number":{"text":"","confidence":"low"},"barcode":{"text":"","confidence":"low"},"format":[],
             "runout":[{"side":"A","text":"SVBB-1-11307 G24 K MASTERED BY CAPITOL","confidence":"high"},
                       {"side":"B","text":"SVBB-1-11307  G24 K  Mastered by Capitol","confidence":"high"}]}
            """, "m");
        Assert.NotNull(r);
        var only = Assert.Single(r.Runouts);
        Assert.Equal("A", only.Side);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    public void Anything_else_is_null(string json) => Assert.Null(OllamaPhotoReader.Read(json, "m"));

    [Fact]
    public async Task It_sends_the_photo_with_the_schema_and_falls_back_on_an_error()
    {
        var model = new Model { Reply = Good };
        var reader = Reader(model);
        var r = await reader.ReadAsync(new StoredImage([1, 2, 3], "image/jpeg"), PhotoSubject.Label, CancellationToken.None);

        Assert.Equal("TWLP 201", r?.CatalogNumber?.Text);
        var body = Assert.Single(model.Bodies);
        Assert.Contains("\"images\":[\"AQID\"]", body, StringComparison.Ordinal);
        Assert.Contains("\"catalog_number\"", body, StringComparison.Ordinal);
        Assert.Contains("label of a record", body, StringComparison.Ordinal);
        // The one model Ask also uses stays loaded, and doesn't think before reading.
        Assert.Contains("\"keep_alive\":-1", body, StringComparison.Ordinal);
        Assert.Contains("\"think\":false", body, StringComparison.Ordinal);

        model.Status = HttpStatusCode.InternalServerError;
        Assert.Null(await reader.ReadAsync(new StoredImage([1], "image/jpeg"), PhotoSubject.Unknown, CancellationToken.None));
    }

    [Fact]
    public async Task A_slow_model_times_out_to_null()
    {
        var reader = Reader(new Model { Delay = TimeSpan.FromSeconds(5) });
        var r = await reader.ReadAsync(new StoredImage([1], "image/jpeg"), PhotoSubject.Unknown, TimeSpan.FromMilliseconds(100), CancellationToken.None);
        Assert.Null(r);
    }

    [Fact]
    public async Task Reading_in_the_background_waits_past_the_time_a_page_would()
    {
        // 5 s is the shortest wait the setting allows; the model takes a little longer than that.
        var reader = Reader(new Model { Reply = Good, Delay = TimeSpan.FromSeconds(7) }, timeoutSeconds: 5);
        var photo = new StoredImage([1], "image/jpeg");
        var onThePage = reader.ReadAsync(photo, PhotoSubject.Unknown, CancellationToken.None);
        var inTheBackground = reader.ReadInBackgroundAsync(photo, PhotoSubject.Unknown, CancellationToken.None);

        Assert.Null(await onThePage);
        Assert.Equal("TWLP 201", (await inTheBackground)?.CatalogNumber?.Text);
    }

    [Theory]
    [InlineData(600, 600)]
    [InlineData(0, 5)]
    [InlineData(5000, 900)]
    public void The_waits_stay_inside_the_http_clients_own_limit(int seconds, int expected)
    {
        var options = new PhotoReaderOptions { TimeoutSeconds = seconds, BackgroundTimeoutSeconds = seconds };
        Assert.Equal(TimeSpan.FromSeconds(expected), options.Timeout);
        Assert.Equal(TimeSpan.FromSeconds(expected), options.BackgroundTimeout);
    }

    [Fact]
    public async Task Without_an_address_it_is_off()
    {
        var reader = new OllamaPhotoReader(new Factory(new Model()), Microsoft.Extensions.Options.Options.Create(new PhotoReaderOptions()), NullLogger<OllamaPhotoReader>.Instance);
        Assert.Equal(PhotoReaderState.Off, reader.State);
        Assert.Null(await reader.ReadAsync(new StoredImage([1], "image/jpeg"), PhotoSubject.Unknown, CancellationToken.None));
        Assert.Equal(LifeHub.Infrastructure.Insights.Ask.ModelState.Off, (await reader.StatusAsync(CancellationToken.None)).State);
    }

    [Fact]
    public async Task Status_says_when_the_model_hasnt_been_pulled()
    {
        var reader = Reader(new Model { Tags = """{"models":[{"name":"llama3.2:3b"}]}""" });
        var status = await reader.StatusAsync(CancellationToken.None);
        Assert.Equal(LifeHub.Infrastructure.Insights.Ask.ModelState.ModelMissing, status.State);
    }

    private static OllamaPhotoReader Reader(Model model, int timeoutSeconds = 120) => new(
        new Factory(model),
        Microsoft.Extensions.Options.Options.Create(new PhotoReaderOptions { OllamaUrl = "http://ollama:11434", Model = "qwen3-vl:2b-instruct", TimeoutSeconds = timeoutSeconds }),
        NullLogger<OllamaPhotoReader>.Instance);

    private sealed class Model : HttpMessageHandler
    {
        public string Reply { get; set; } = "{}";
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public TimeSpan Delay { get; set; }
        public string Tags { get; set; } = """{"models":[{"name":"qwen3-vl:2b-instruct"}]}""";
        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri!.AbsolutePath == "/api/tags")
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Tags, Encoding.UTF8, "application/json") };
            await Task.Delay(Delay, ct);
            Bodies.Add(await request.Content!.ReadAsStringAsync(ct));
            var json = System.Text.Json.JsonSerializer.Serialize(new { message = new { role = "assistant", content = Reply } });
            return new HttpResponseMessage(Status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}
