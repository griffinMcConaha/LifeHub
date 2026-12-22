using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LifeHub.Core.Mail;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Infrastructure.Mail;
using LifeHub.Infrastructure.Platform;

namespace LifeHub.Infrastructure.Insights;

/// <summary>What the follow-up check found, or why it couldn't look.</summary>
public sealed record FollowUpList(IReadOnlyList<FollowUp> Items, string? Problem, DateTimeOffset CheckedAt);

/// <summary>
/// Follow-ups from your mail (decision 091), through the shared mail link (decision 080). Mail is held in
/// memory for the check only; what's stored is a hash of each follow-up you hid or turned into a task.
/// </summary>
public sealed class MailFollowUpService(IMailbox mailbox, MailOptions mail, PlatformSettings settings, LifeOsService life, TimeProvider clock)
{
    public const string HandledKey = "insights.followups.handled";
    public const int MaxRead = 120;
    private const int MaxHandled = 500;
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(30);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private FollowUpList? _last;

    public bool IsConfigured => mailbox.IsConfigured;

    public string MailboxName => mailbox.Name;

    /// <summary>The list, read again from the mailbox when it's older than half an hour or <paramref name="fresh"/> asks.</summary>
    public async Task<FollowUpList> ListAsync(bool fresh = false, CancellationToken ct = default)
    {
        if (!mailbox.IsConfigured) return new([], "Mail isn't set up.", clock.GetUtcNow());
        await _gate.WaitAsync(ct);
        try
        {
            var now = clock.GetUtcNow();
            if (!fresh && _last is { Problem: null } last && now - last.CheckedAt < Fresh) return await WithoutHandledAsync(last, ct);
            var inbox = await mailbox.SearchAsync(MailFollowUps.InboxQuery, MaxRead, ct);
            if (!inbox.Ok) return _last = new([], inbox.Problem, now);
            var sent = await mailbox.SearchAsync(MailFollowUps.SentQuery, MaxRead, ct);
            if (!sent.Ok) return _last = new([], sent.Problem, now);
            var handled = await HandledAsync(ct);
            var items = MailFollowUps.Find(inbox.Messages, sent.Messages, mail.User, now, new HashSet<string>(inbox.Messages.Concat(sent.Messages).Select(m => m.Id).Where(id => handled.Contains(Hash(id)))));
            return _last = new(items, null, now);
        }
        finally { _gate.Release(); }
    }

    private async Task<FollowUpList> WithoutHandledAsync(FollowUpList list, CancellationToken ct)
    {
        var handled = await HandledAsync(ct);
        return list with { Items = [.. list.Items.Where(f => !handled.Contains(Hash(f.MessageId)))] };
    }

    /// <summary>Hides a follow-up for good.</summary>
    public Task HideAsync(string messageId, CancellationToken ct = default) => MarkAsync(messageId, ct);

    /// <summary>Makes a task for today from the follow-up, and hides it here. Returns the task's title.</summary>
    public async Task<string> AddTaskAsync(FollowUp followUp, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(followUp);
        var task = await life.AddTaskAsync(followUp.TaskTitle, 10, life.Today, "Mail", ct: ct);
        await MarkAsync(followUp.MessageId, ct);
        return task.Title;
    }

    private async Task MarkAsync(string messageId, CancellationToken ct)
    {
        var handled = await HandledAsync(ct);
        var h = Hash(messageId);
        if (handled.Contains(h)) return;
        var list = (await HandledListAsync(ct)).Append(h).TakeLast(MaxHandled).ToList();
        await settings.SetAsync(HandledKey, JsonSerializer.Serialize(list, Json), ct);
    }

    private async Task<HashSet<string>> HandledAsync(CancellationToken ct) => [.. await HandledListAsync(ct)];

    private async Task<List<string>> HandledListAsync(CancellationToken ct)
    {
        var raw = await settings.GetAsync(HandledKey, ct);
        if (string.IsNullOrWhiteSpace(raw)) return [];
        try { return JsonSerializer.Deserialize<List<string>>(raw, Json) ?? []; }
        catch (JsonException) { return []; }
    }

    /// <summary>Message ids aren't kept as they are; a short hash is enough to know one was handled.</summary>
    private static string Hash(string id) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id)))[..16];
}
