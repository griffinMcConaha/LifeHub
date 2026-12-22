using LifeHub.Core.Closet;
using LifeHub.Core.MediaVault.Photos;
using LifeHub.Core.MediaVault.Storage;
using LifeHub.Infrastructure.Closet;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;

namespace LifeHub.Tests.Infrastructure.Closet;

public sealed class ClosetServiceTests : IDisposable
{
    private static readonly StoredImage Photo = new([1, 2, 3], "image/jpeg");
    private static readonly StoredImage Small = new([1], "image/jpeg");

    private readonly TestDb _db = new();
    private readonly InMemoryStorage _storage = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 22, 17, 0, 0));
    private readonly ClosetSignal _signal = new();

    public void Dispose() => _db.Dispose();

    private ClosetService Service(IClothingReader reader) => new(_db, _storage, reader, _clock, _signal);
    private ClosetPhotoReader Reader(ClosetService closet, IClothingReader reader) => new(closet, reader, _storage, NullLogger<ClosetPhotoReader>.Instance);

    /// <summary>Answers with whatever the test sets, and can do something while "reading".</summary>
    private sealed class Scripted(PhotoReaderState state = PhotoReaderState.Ready) : IClothingReader
    {
        public PhotoReaderState State => state;
        public string Name => "scripted";
        public int Calls { get; private set; }
        public Func<ClothingPhoto, Task<ClothingReading?>> Answer { get; set; } = _ => Task.FromResult<ClothingReading?>(null);
        public Task<ClothingReading?> ReadAsync(StoredImage photo, ClothingPhoto shows, CancellationToken cancellationToken)
        {
            Calls++;
            return Answer(shows);
        }
    }

    private static async Task<ClothingItem> Only(ClosetService closet) => Assert.Single(await closet.AllAsync());

    [Fact]
    public async Task A_photo_is_read_in_the_background_and_waits_for_the_owner()
    {
        var reader = new Scripted { Answer = _ => Task.FromResult<ClothingReading?>(new() { Kind = ClothingKind.Shirt, Color = ClothingColor.Navy, Pattern = ClothingPattern.Plaid, Unsure = [ClosetFields.Color] }) };
        var closet = Service(reader);
        var told = 0;
        _signal.Changed += () => told++;

        await closet.AddPhotoAsync(Photo, Small);
        Assert.True((await Only(closet)).Reading);
        Assert.True(await _signal.WaitAsync(TimeSpan.Zero, CancellationToken.None));

        Assert.Equal(1, await Reader(closet, reader).ReadWaitingAsync(CancellationToken.None));

        var item = await Only(closet);
        Assert.Equal((ClothingKind.Shirt, ClothingColor.Navy, ClothingPattern.Plaid), (item.Kind, item.Color!.Value, item.Pattern!.Value));
        Assert.Null(item.Size);
        Assert.True(ClosetViews.ToCheck(item));
        Assert.True(ClosetViews.IsUnsure(item, ClosetFields.Color));
        Assert.Equal(1, told);

        await closet.SaveAsync(item.Id, new ClothingEdit { Kind = ClothingKind.Shirt, Color = ClothingColor.Black, Size = " M " });
        item = await Only(closet);
        Assert.True(item.Checked);
        Assert.Equal((ClothingColor.Black, "M"), (item.Color!.Value, item.Size));
        Assert.False(ClosetViews.IsUnsure(item, ClosetFields.Color));
    }

    [Fact]
    public async Task What_the_owner_saves_while_a_photo_is_being_read_stays()
    {
        var reader = new Scripted();
        var closet = Service(reader);
        var id = await closet.AddPhotoAsync(Photo, null);
        reader.Answer = async _ =>
        {
            await closet.SaveAsync(id, new ClothingEdit { Kind = ClothingKind.Hoodie, Color = ClothingColor.Gray });
            return new ClothingReading { Kind = ClothingKind.Coat, Color = ClothingColor.Red, Brand = "Wrong" };
        };

        await Reader(closet, reader).ReadWaitingAsync(CancellationToken.None);

        var item = await Only(closet);
        Assert.Equal((ClothingKind.Hoodie, ClothingColor.Gray, null, true), (item.Kind, item.Color!.Value, item.Brand, item.Checked));
        Assert.False(item.Reading);
    }

    [Fact]
    public async Task The_tag_fills_in_only_what_is_empty()
    {
        var reader = new Scripted { Answer = _ => Task.FromResult<ClothingReading?>(new() { Brand = "Tag Brand", Size = "M", Material = "100% cotton" }) };
        var closet = Service(reader);
        var id = await closet.AddAsync(new ClothingEdit { Kind = ClothingKind.Tee, Brand = "My words" });
        Assert.True((await Only(closet)).Checked);

        await closet.AddTagPhotoAsync(id, Photo);
        Assert.True((await Only(closet)).Reading);
        await Reader(closet, reader).ReadWaitingAsync(CancellationToken.None);

        var item = await Only(closet);
        Assert.Equal(("My words", "M", "100% cotton"), (item.Brand, item.Size, item.Material));
        Assert.Equal(ClothingKind.Tee, item.Kind);
        Assert.True(ClosetViews.ToCheck(item));
    }

    [Fact]
    public async Task The_tags_brand_replaces_a_logo_guess()
    {
        var reader = new Scripted
        {
            Answer = shows => Task.FromResult<ClothingReading?>(shows == ClothingPhoto.Piece
                ? new() { Kind = ClothingKind.Tee, Brand = "Nothfeld", Unsure = [ClosetFields.Brand] }
                : new() { Brand = "Northfield", Size = "M" }),
        };
        var closet = Service(reader);
        var id = await closet.AddPhotoAsync(Photo, null);
        await closet.AddTagPhotoAsync(id, Photo);

        await Reader(closet, reader).ReadWaitingAsync(CancellationToken.None);

        var item = await Only(closet);
        Assert.Equal(("Northfield", "M"), (item.Brand, item.Size));
        Assert.False(ClosetViews.IsUnsure(item, ClosetFields.Brand));
    }

    [Fact]
    public async Task A_photo_that_cant_be_read_is_tried_three_times_then_left_to_the_owner()
    {
        var reader = new Scripted();
        var closet = Service(reader);
        await closet.AddPhotoAsync(Photo, null);

        for (var i = 0; i < ClosetService.MaxReadAttempts; i++)
        {
            Assert.True((await Only(closet)).Reading);
            Assert.Equal(0, await Reader(closet, reader).ReadWaitingAsync(CancellationToken.None));
        }

        var item = await Only(closet);
        Assert.True(ClosetViews.ToCheck(item));
        Assert.Equal(ClosetService.MaxReadAttempts, reader.Calls);
    }

    [Fact]
    public async Task A_reader_that_is_down_doesnt_use_up_every_photos_tries()
    {
        var reader = new Scripted();
        var closet = Service(reader);
        for (var i = 0; i < 5; i++) await closet.AddPhotoAsync(Photo, null);

        await Reader(closet, reader).ReadWaitingAsync(CancellationToken.None);

        Assert.Equal(2, reader.Calls);
        Assert.Equal(3, (await closet.AllAsync()).Count(i => i.ReadAttempts == 0));
    }

    [Fact]
    public async Task Without_a_reader_a_photo_goes_straight_to_the_owner()
    {
        var reader = new Scripted(PhotoReaderState.Off);
        var closet = Service(reader);
        await closet.AddPhotoAsync(Photo, null);

        Assert.True(ClosetViews.ToCheck(await Only(closet)));
        Assert.Equal(0, await Reader(closet, reader).ReadWaitingAsync(CancellationToken.None));
        Assert.Equal(0, reader.Calls);
    }

    [Fact]
    public async Task Removing_a_piece_removes_its_photos()
    {
        var closet = Service(new Scripted());
        var id = await closet.AddPhotoAsync(Photo, null);
        await closet.AddTagPhotoAsync(id, Photo);
        await closet.AddTagPhotoAsync(id, Photo); // a retake replaces the first
        Assert.Equal(2, _storage.Files.Count);

        await closet.DeleteAsync(id);

        Assert.Empty(await closet.AllAsync());
        Assert.Empty(_storage.Files);
        Assert.False(await closet.SaveAsync(id, new ClothingEdit()));
    }
}
