using LifeHub.Core.Calendar;

namespace LifeHub.Tests.Core.Calendar;

public sealed class GoogleCalendarSyncTests
{
    private static readonly DateOnly Day = new(2026, 12, 10);
    private static readonly TimeZoneInfo NewYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    private static CalendarEntry Entry(string title, EntryKind kind = EntryKind.TaskDue, TimeOnly? start = null, TimeOnly? end = null, bool done = false) =>
        new(Day, start, end, title, kind, "lifeos", null, "/lifeos", done, kind == EntryKind.Bill ? 1200m : null);

    [Fact]
    public void Open_items_become_events_with_stable_google_safe_ids()
    {
        var events = GoogleCalendarSync.Desired(
            [Entry("Taxes"), Entry("Taxes"), Entry("Old", done: true), Entry("Rent", EntryKind.Bill)], NewYork, null);

        Assert.Equal(["Due: Taxes", "Bill: Rent"], events.Select(e => e.Summary));
        Assert.All(events, e => Assert.Matches("^lh[0-9a-f]{32}$", e.Id));
        Assert.Equal(GoogleCalendarSync.EventId(Entry("Taxes")), events[0].Id);
        Assert.Equal(Day, events[0].Date);
        Assert.DoesNotContain("1200", events[1].Summary, StringComparison.Ordinal); // no amounts
    }

    [Fact]
    public void Timed_blocks_are_written_in_utc_and_reminders_get_a_short_slot()
    {
        var events = GoogleCalendarSync.Desired(
            [Entry("Deep work", EntryKind.Block, new TimeOnly(9, 0), new TimeOnly(11, 30)), Entry("Call", EntryKind.Reminder, new TimeOnly(18, 0))], NewYork, null);

        var block = events[0];
        Assert.False(block.AllDay);
        Assert.Equal(new DateTime(2026, 12, 10, 14, 0, 0, DateTimeKind.Utc), block.StartUtc);
        Assert.Equal(new DateTime(2026, 12, 10, 16, 30, 0, DateTimeKind.Utc), block.EndUtc);
        Assert.Equal(TimeSpan.FromMinutes(15), events[1].EndUtc - events[1].StartUtc);
    }

    [Fact]
    public void Links_are_added_only_for_an_https_address()
    {
        Assert.Equal("https://hub.example.com/lifeos", GoogleCalendarSync.Desired([Entry("Taxes")], NewYork, "https://hub.example.com/").Single().Url);
        Assert.Null(GoogleCalendarSync.Desired([Entry("Taxes")], NewYork, "http://hub.example.com/").Single().Url);
    }

    [Fact]
    public void The_plan_inserts_new_updates_changed_and_deletes_only_what_is_gone()
    {
        var keep = new SyncEvent("lhkeep", "Due: Keep", Day, null, null, null);
        var changed = new SyncEvent("lhchanged", "Due: Changed", Day, null, null, null);
        var fresh = new SyncEvent("lhnew", "Due: New", Day, null, null, null);

        var plan = GoogleCalendarSync.Plan([keep, changed, fresh],
            [new SyncedEvent("lhkeep", keep.Hash), new SyncedEvent("lhchanged", "old"), new SyncedEvent("lhgone", "x")]);

        Assert.Equal(["lhnew"], plan.Insert.Select(e => e.Id));
        Assert.Equal(["lhchanged"], plan.Update.Select(e => e.Id));
        Assert.Equal(["lhgone"], plan.Delete);
        Assert.Equal(3, plan.Changes);
    }

    [Fact]
    public void The_hash_changes_with_anything_written()
    {
        var a = new SyncEvent("lh1", "Due: A", Day, null, null, null);
        Assert.Equal(a.Hash, (a with { }).Hash);
        Assert.NotEqual(a.Hash, (a with { Summary = "Due: B" }).Hash);
        Assert.NotEqual(a.Hash, (a with { Date = Day.AddDays(1) }).Hash);
        Assert.NotEqual(a.Hash, (a with { Url = "https://x.example/" }).Hash);
    }
}
