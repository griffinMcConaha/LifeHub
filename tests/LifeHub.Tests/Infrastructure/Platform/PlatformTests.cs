using LifeHub.Core.Platform;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.Platform;

public sealed class ApiTokensTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 9, 12, 0, 0));
    private readonly ApiTokens _tokens;

    public ApiTokensTests() => _tokens = new ApiTokens(_db, _clock);

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Only_the_hash_is_stored_and_the_plain_token_validates()
    {
        var made = await _tokens.CreateAsync("iPhone");

        Assert.StartsWith("lh_", made.PlainText);
        Assert.True(made.PlainText.Length > 40);
        await using var db = _db.CreateDbContext();
        var row = Assert.Single(db.ApiTokens);
        Assert.NotEqual(made.PlainText, row.Hash);
        Assert.DoesNotContain(made.PlainText, row.Hash + row.Prefix + row.Name);
        Assert.Equal(made.PlainText[..7], row.Prefix);

        _clock.Now = _clock.Now.AddHours(1);
        var valid = await _tokens.ValidateAsync(made.PlainText);
        Assert.NotNull(valid);
        Assert.Equal(_clock.Now, valid.LastUsedAt);
    }

    [Fact]
    public async Task Feed_and_shortcuts_tokens_never_open_each_other()
    {
        var feed = await _tokens.CreateAsync("Calendar", ApiTokenScope.CalendarFeed);
        var shortcuts = await _tokens.CreateAsync("iPhone");

        Assert.StartsWith("lhcal_", feed.PlainText);
        Assert.NotNull(await _tokens.ValidateAsync(feed.PlainText, ApiTokenScope.CalendarFeed));
        Assert.Null(await _tokens.ValidateAsync(feed.PlainText));
        Assert.Null(await _tokens.ValidateAsync(shortcuts.PlainText, ApiTokenScope.CalendarFeed));
        Assert.Equal("iPhone", Assert.Single(await _tokens.ListAsync()).Name);
        Assert.Equal("Calendar", Assert.Single(await _tokens.ListAsync(ApiTokenScope.CalendarFeed)).Name);

        await _tokens.RevokeAsync(feed.Token.Id);
        Assert.Null(await _tokens.ValidateAsync(feed.PlainText, ApiTokenScope.CalendarFeed));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("lh_wrong")]
    [InlineData("not-a-token")]
    public async Task Unknown_or_malformed_tokens_fail(string? plain)
    {
        await _tokens.CreateAsync("iPhone");
        Assert.Null(await _tokens.ValidateAsync(plain));
    }

    [Fact]
    public async Task Revoked_tokens_stop_working()
    {
        var made = await _tokens.CreateAsync("iPhone");
        await _tokens.RevokeAsync(made.Token.Id);
        Assert.Null(await _tokens.ValidateAsync(made.PlainText));
    }
}

public sealed class PlatformSettingsTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly string _dir = Directory.CreateTempSubdirectory("lifehub-settings-").FullName;
    private readonly PlatformSettings _settings;

    public PlatformSettingsTests() =>
        _settings = new PlatformSettings(_db, Options.Create(new LifeHubOptions { StoragePath = _dir }), new FixedClock(new DateTime(2026, 12, 9, 2, 0, 0)));

    public void Dispose()
    {
        _db.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(-5, false)]
    [InlineData(100_001, false)]
    [InlineData(85, true)]
    public async Task Collection_target_must_be_sensible(int target, bool accepted)
    {
        Assert.Equal(accepted, await _settings.SetCollectionTargetAsync(target));
        Assert.Equal(accepted ? "85" : null, await _settings.GetAsync(SettingKeys.CollectionTarget));
    }

    [Fact]
    public async Task Push_to_discogs_is_off_until_turned_on()
    {
        Assert.False(await _settings.GetPushToDiscogsAsync());
        await _settings.SetPushToDiscogsAsync(true);
        Assert.True(await _settings.GetPushToDiscogsAsync());
    }

    [Fact]
    public async Task Backup_now_drops_a_trigger_file_for_the_backup_job()
    {
        var at = await _settings.RequestBackupAsync();

        var file = Path.Combine(_dir, PlatformSettings.BackupTriggerFile);
        Assert.True(File.Exists(file));
        Assert.StartsWith("2026-12-09T02:00:00", await File.ReadAllTextAsync(file));
        Assert.Equal(at, await _settings.GetDateAsync(SettingKeys.BackupRequestedAt));
    }
}
