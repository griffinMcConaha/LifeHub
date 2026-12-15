using System.Collections.Concurrent;
using LifeHub.Infrastructure.Insights.Ask;
using LifeHub.Infrastructure.Options;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Options;

namespace LifeHub.Web.Insights;

/// <summary>One question and its answer in the Ask chat. A drafted task or reminder remembers if it was saved or discarded.</summary>
public sealed class AskTurn(int id, AskResult result, DateTimeOffset at)
{
    public int Id { get; } = id;
    public AskResult Result { get; } = result;
    public DateTimeOffset At { get; } = at;
    public string? DraftSaved { get; internal set; }
    public bool DraftDiscarded { get; internal set; }
}

/// <summary>
/// The Ask conversations, kept in server memory per signed-in user (decision 054): the chat panel,
/// the Ask page and the Home ask box all show the same thread, across pages, reloads and devices.
/// Nothing is written to the database or the browser, so a server restart clears it, and a thread
/// left alone for a day is dropped.
/// </summary>
public sealed class AskConversationStore(TimeProvider clock)
{
    public const int MaxTurns = 50;
    public static readonly TimeSpan KeepIdle = TimeSpan.FromDays(1);

    private sealed class Thread
    {
        public readonly List<AskTurn> Turns = [];
        public int Next;
        public DateTimeOffset Touched;
    }

    private readonly ConcurrentDictionary<string, Thread> _threads = new(StringComparer.Ordinal);

    /// <summary>Raised with the conversation key after it changes, so every open view of it updates.</summary>
    public event Action<string>? Changed;

    public IReadOnlyList<AskTurn> Turns(string key)
    {
        Prune();
        if (!_threads.TryGetValue(key, out var t)) return [];
        lock (t) return [.. t.Turns];
    }

    public AskTurn Add(string key, AskResult result)
    {
        var now = clock.GetUtcNow();
        var t = _threads.GetOrAdd(key, _ => new Thread());
        AskTurn turn;
        lock (t)
        {
            turn = new AskTurn(t.Next++, result, now);
            t.Turns.Add(turn);
            if (t.Turns.Count > MaxTurns) t.Turns.RemoveRange(0, t.Turns.Count - MaxTurns);
            t.Touched = now;
        }
        Changed?.Invoke(key);
        return turn;
    }

    public void MarkDraft(string key, int turnId, string? saved, bool discarded)
    {
        if (!_threads.TryGetValue(key, out var t)) return;
        lock (t)
        {
            var turn = t.Turns.FirstOrDefault(x => x.Id == turnId);
            if (turn is null) return;
            turn.DraftSaved = saved ?? turn.DraftSaved;
            turn.DraftDiscarded |= discarded;
        }
        Changed?.Invoke(key);
    }

    public void Clear(string key)
    {
        _threads.TryRemove(key, out _);
        Changed?.Invoke(key);
    }

    private void Prune()
    {
        var cutoff = clock.GetUtcNow() - KeepIdle;
        foreach (var (key, t) in _threads)
        {
            if (t.Touched < cutoff) _threads.TryRemove(key, out _);
        }
    }
}

/// <summary>
/// This browser tab's view of the owner's Ask thread. In the public demo every visitor gets a
/// thread of their own for the visit instead, so strangers never see each other's questions.
/// </summary>
public sealed class AskChat : IDisposable
{
    private readonly AskConversationStore _store;
    private readonly AskService _ask;
    private readonly AuthenticationStateProvider _auth;
    private readonly bool _demo;
    private readonly string _visit = Guid.NewGuid().ToString("N");
    private string? _key;

    public AskChat(AskConversationStore store, AskService ask, AuthenticationStateProvider auth, IOptions<LifeHubOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _store = store;
        _ask = ask;
        _auth = auth;
        _demo = options.Value.Demo;
        _store.Changed += OnStoreChanged;
    }

    public event Action? Changed;

    /// <summary>The question being looked up right now, shown as sent while the answer comes.</summary>
    public string? Pending { get; private set; }
    public bool Busy => Pending is not null;
    public bool UsesModel => _ask.UsesModel;
    public string ModelName => _ask.ModelName;

    public async Task<IReadOnlyList<AskTurn>> TurnsAsync() => _store.Turns(await KeyAsync());

    public async Task AskAsync(string question)
    {
        if (Busy || string.IsNullOrWhiteSpace(question)) return;
        Pending = question.Trim();
        Changed?.Invoke();
        try
        {
            var previous = _store.Turns(await KeyAsync()).LastOrDefault()?.Result.Request;
            var result = await _ask.AskAsync(Pending, previous: previous);
            _store.Add(await KeyAsync(), result);
        }
        finally
        {
            Pending = null;
            Changed?.Invoke();
        }
    }

    public async Task MarkDraftAsync(int turnId, string? saved, bool discarded) =>
        _store.MarkDraft(await KeyAsync(), turnId, saved, discarded);

    public async Task ClearAsync() => _store.Clear(await KeyAsync());

    private async Task<string> KeyAsync()
    {
        if (_key is not null) return _key;
        if (_demo) return _key = "demo:" + _visit;
        var user = (await _auth.GetAuthenticationStateAsync()).User;
        var id = user.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? user.Identity?.Name;
        return _key = "user:" + (id ?? _visit);
    }

    private void OnStoreChanged(string key)
    {
        if (key == _key) Changed?.Invoke();
    }

    public void Dispose() => _store.Changed -= OnStoreChanged;
}
