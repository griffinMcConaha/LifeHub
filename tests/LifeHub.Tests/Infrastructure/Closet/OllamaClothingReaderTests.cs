using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using LifeHub.Core.Closet;
using LifeHub.Core.MediaVault.Photos;
using LifeHub.Core.MediaVault.Storage;
using LifeHub.Infrastructure.Closet;
using LifeHub.Infrastructure.MediaVault.Photos;
using Microsoft.Extensions.Logging.Abstractions;

namespace LifeHub.Tests.Infrastructure.Closet;

public sealed class OllamaClothingReaderTests
{
    [Fact]
    public void Reads_a_piece()
    {
        var r = OllamaClothingReader.Read("""{"kind":"shirt","color":"light_blue","second_color":"none","pattern":"plaid","brand":"","unsure":["color","size"]}""", ClothingPhoto.Piece);

        Assert.NotNull(r);
        Assert.Equal((ClothingKind.Shirt, ClothingColor.LightBlue, ClothingPattern.Plaid), (r.Kind!.Value, r.Color!.Value, r.Pattern!.Value));
        Assert.Null(r.SecondColor);
        Assert.Null(r.Brand);
        Assert.Equal([ClosetFields.Color], r.Unsure); // "size" isn't something a piece's photo is asked for
    }

    [Fact]
    public void A_logo_is_always_worth_a_second_look()
    {
        var r = OllamaClothingReader.Read("""{"kind":"hoodie","color":"gray","second_color":"none","pattern":"graphic","brand":" North  field ","unsure":[]}""", ClothingPhoto.Piece);
        Assert.Equal("North field", r!.Brand);
        Assert.Equal([ClosetFields.Brand], r.Unsure);
    }

    [Fact]
    public void Drops_what_isnt_on_the_lists_and_sizes_offered_from_a_piece()
    {
        var r = OllamaClothingReader.Read("""{"kind":"poncho","color":"charcoal","pattern":3,"brand":"unknown","size":"M"}""", ClothingPhoto.Piece);
        Assert.NotNull(r);
        Assert.Null(r.Kind);
        Assert.Null(r.Color);
        Assert.Null(r.Pattern);
        Assert.Null(r.Brand);
        Assert.Null(r.Size);
    }

    [Fact]
    public void Reads_a_tag_and_keeps_only_a_real_size()
    {
        var r = OllamaClothingReader.Read("""{"brand":"Alder & Co","size":"W32 L30","material":"98% cotton, 2% elastane","unsure":["size"]}""", ClothingPhoto.Tag);
        Assert.Equal(("Alder & Co", "32x30", "98% cotton, 2% elastane"), (r!.Brand, r.Size, r.Material));
        Assert.Equal([ClosetFields.Size], r.Unsure);

        var noSize = OllamaClothingReader.Read("""{"brand":"","size":"STYLE 0193","material":"n/a","unsure":["size"]}""", ClothingPhoto.Tag);
        Assert.Null(noSize!.Size);
        Assert.Null(noSize.Material);
        Assert.Empty(noSize.Unsure);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{\"kind\":\"shi")]
    [InlineData("[1,2]")]
    public void An_answer_in_another_shape_is_a_failed_try(string json) => Assert.Null(OllamaClothingReader.Read(json, ClothingPhoto.Piece));

    [Fact]
    public async Task Asks_the_photo_readers_own_model_and_sends_the_photo_nowhere_else()
    {
        var server = new Server("""{"brand":"Alder & Co","size":"M","material":"100% cotton","unsure":[]}""");
        var options = new PhotoReaderOptions { OllamaUrl = "http://ollama:11434" };
        var reader = new OllamaClothingReader(new Factory(server), Microsoft.Extensions.Options.Options.Create(options), NullLogger<OllamaClothingReader>.Instance);
        Assert.Equal(PhotoReaderState.Ready, reader.State);

        var r = await reader.ReadAsync(new StoredImage([1, 2, 3], "image/jpeg"), ClothingPhoto.Tag, CancellationToken.None);

        Assert.Equal("M", r!.Size);
        var (uri, body) = Assert.Single(server.Asked);
        Assert.Equal("http://ollama:11434/api/chat", uri.ToString());
        Assert.Equal(options.Model, body["model"]!.GetValue<string>());
        Assert.False(body["think"]!.GetValue<bool>());
        Assert.Equal(Convert.ToBase64String([1, 2, 3]), body["messages"]![1]!["images"]![0]!.GetValue<string>());
    }

    [Fact]
    public async Task With_no_server_set_it_is_off()
    {
        var reader = new OllamaClothingReader(new Factory(new Server("{}")), Microsoft.Extensions.Options.Options.Create(new PhotoReaderOptions()), NullLogger<OllamaClothingReader>.Instance);
        Assert.Equal(PhotoReaderState.Off, reader.State);
        Assert.Null(await reader.ReadAsync(new StoredImage([1], "image/jpeg"), ClothingPhoto.Piece, CancellationToken.None));
    }

    private sealed class Server(string answer) : HttpMessageHandler
    {
        public List<(Uri Uri, JsonNode Body)> Asked { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add((request.RequestUri!, JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!));
            var reply = new JsonObject { ["message"] = new JsonObject { ["content"] = answer } };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(reply.ToJsonString(), Encoding.UTF8, "application/json") };
        }
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}
