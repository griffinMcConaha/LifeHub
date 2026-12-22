using LifeHub.Core.LifeOs;
using LifeHub.Core.Mail;
using LifeHub.Infrastructure.Insights;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Infrastructure.Mail;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using LifeHub.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.Insights;

public sealed class MailFollowUpServiceTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 21, 18, 0, 0, DateTimeKind.Utc));
    private readonly Box _box;
    private readonly MailFollowUpService _service;

    private sealed class Box(TimeProvider clock) : IMailbox
    {
        public bool IsConfigured { get; set; } = true;
        public string Name => "Test mail";
        public int Searches { get; private set; }
        public string? Problem { get; set; }

        public Task<MailReadResult> SearchAsync(string gmailQuery, int max, CancellationToken cancellationToken)
        {
            Searches++;
            if (Problem is not null) return Task.FromResult(MailReadResult.Failed(Problem));
            var now = clock.GetUtcNow();
            IReadOnlyList<MailMessage> list = gmailQuery.StartsWith("in:sent", StringComparison.Ordinal)
                ? [new("s1", now.AddDays(-5), "me@example.com", "Me", "Address change", "Could you confirm my new address?")]
                : [new("i1", now.AddDays(-2), "dana@example.com", "Dana", "Saturday plans", "Are you free Saturday?")];
            return Task.FromResult(new MailReadResult(list, null));
        }
    }

    public MailFollowUpServiceTests()
    {
        var settings = new PlatformSettings(_db, Options.Create(new LifeHubOptions()), _clock);
        _box = new Box(_clock);
        _service = new MailFollowUpService(_box, new MailOptions { User = "me@example.com" }, settings, new LifeOsService(_db, settings, _clock), _clock);
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Lists_both_kinds_and_reuses_a_recent_check()
    {
        var list = await _service.ListAsync();
        Assert.Null(list.Problem);
        Assert.Equal([FollowUpKind.Reply, FollowUpKind.Nudge], list.Items.Select(f => f.Kind));
        await _service.ListAsync();
        Assert.Equal(2, _box.Searches);
        await _service.ListAsync(fresh: true);
        Assert.Equal(4, _box.Searches);
    }

    [Fact]
    public async Task A_task_is_made_only_when_asked_and_that_follow_up_goes()
    {
        var reply = (await _service.ListAsync()).Items[0];
        Assert.Equal("Reply to Dana: Saturday plans", await _service.AddTaskAsync(reply));

        await using (var db = _db.CreateDbContext())
        {
            var task = Assert.Single(db.LifeTasks.AsNoTracking());
            Assert.Equal(("Reply to Dana: Saturday plans", "Mail"), (task.Title, task.Area));
        }
        Assert.Equal([FollowUpKind.Nudge], (await _service.ListAsync()).Items.Select(f => f.Kind));
        await _service.HideAsync((await _service.ListAsync()).Items[0].MessageId);
        Assert.Empty((await _service.ListAsync(fresh: true)).Items);
    }

    [Fact]
    public async Task Says_when_mail_isnt_set_up_or_cant_be_read()
    {
        _box.IsConfigured = false;
        Assert.Equal("Mail isn't set up.", (await _service.ListAsync()).Problem);
        _box.IsConfigured = true;
        _box.Problem = "Gmail didn't accept the app password.";
        Assert.Equal("Gmail didn't accept the app password.", (await _service.ListAsync(fresh: true)).Problem);
    }
}
