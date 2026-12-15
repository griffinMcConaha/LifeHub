using LifeHub.Core.Insights.Ask;
using LifeHub.Infrastructure.Insights.Ask;
using LifeHub.Web.Insights;

namespace LifeHub.Tests.Web;

public sealed class AskConversationTests
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static AskResult Result(string q) => new(q, new AskRequest(AskTool.Help), new AskAnswer("ok", []), false);

    [Fact]
    public void Threads_are_kept_per_key_in_order_capped_and_dropped_when_idle()
    {
        var clock = new Clock(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));
        var store = new AskConversationStore(clock);
        var changed = new List<string>();
        store.Changed += changed.Add;

        for (var i = 0; i < AskConversationStore.MaxTurns + 5; i++) store.Add("user:a", Result($"q{i}"));
        store.Add("user:b", Result("other"));

        var a = store.Turns("user:a");
        Assert.Equal(AskConversationStore.MaxTurns, a.Count);
        Assert.Equal("q5", a[0].Result.Question);              // oldest dropped first
        Assert.Equal($"q{AskConversationStore.MaxTurns + 4}", a[^1].Result.Question);
        Assert.Single(store.Turns("user:b"));
        Assert.Contains("user:b", changed);

        store.MarkDraft("user:a", a[^1].Id, "Task saved.", false);
        Assert.Equal("Task saved.", store.Turns("user:a")[^1].DraftSaved);

        clock.Now += AskConversationStore.KeepIdle + TimeSpan.FromMinutes(1);
        Assert.Empty(store.Turns("user:a"));
    }

    [Fact]
    public void Clear_empties_one_thread()
    {
        var store = new AskConversationStore(TimeProvider.System);
        store.Add("k", Result("q"));
        store.Clear("k");
        Assert.Empty(store.Turns("k"));
    }
}
