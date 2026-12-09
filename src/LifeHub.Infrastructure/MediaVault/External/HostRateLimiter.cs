namespace LifeHub.Infrastructure.MediaVault.External;

/// <summary>
/// One per API, shared by every request to it: spaces requests at least <see cref="Interval"/>
/// apart (MusicBrainz asks for one per second; Discogs allows 60 a minute with a token).
/// </summary>
public sealed class RateGate(TimeSpan interval, TimeProvider clock) : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTimeOffset _next = DateTimeOffset.MinValue;

    public TimeSpan Interval { get; } = interval;

    public async Task WaitAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var wait = _next - clock.GetUtcNow();
            if (wait > TimeSpan.Zero) await Task.Delay(wait, clock, cancellationToken);
            _next = clock.GetUtcNow() + Interval;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();
}

/// <summary>Sits inside the retry handler, so retries wait their turn too.</summary>
public sealed class HostRateLimiter(RateGate gate) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        return await base.SendAsync(request, cancellationToken);
    }
}
