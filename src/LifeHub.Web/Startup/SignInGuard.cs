using System.Net;
using System.Net.Sockets;

namespace LifeHub.Web.Startup;

/// <summary>
/// Slows down password guessing without letting anyone lock the owner out (decision 067).
/// LifeHub has one account, so locking the account after wrong passwords handed every visitor a
/// way to keep the owner out. Instead wrong passwords pause the address they came from, and only
/// a flood from many addresses at once pauses sign-in for devices LifeHub hasn't seen before.
/// A device the owner has signed in on (<see cref="KnownDevices"/>) is never paused.
/// </summary>
public sealed class SignInGuard(TimeProvider clock)
{
    /// <summary>Wrong passwords from one address before that address is paused.</summary>
    public const int FailuresPerAddress = 5;
    /// <summary>Wrong passwords from all addresses together before new devices are paused.</summary>
    public const int FailuresEverywhere = 50;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Queue<DateTimeOffset>> _byAddress = new(StringComparer.Ordinal);
    private readonly Queue<DateTimeOffset> _everywhere = new();

    /// <summary>Why and for how long a sign-in from <paramref name="address"/> has to wait, or null to go ahead.</summary>
    public SignInPause? Check(string address, bool knownDevice)
    {
        if (knownDevice) return null;
        lock (_gate)
        {
            var now = clock.GetUtcNow();
            Prune(now);
            if (_byAddress.TryGetValue(address, out var failures) && failures.Count >= FailuresPerAddress)
                return new SignInPause(failures.Peek() + Window - now, Everywhere: false);
            if (_everywhere.Count >= FailuresEverywhere)
                return new SignInPause(_everywhere.Peek() + Window - now, Everywhere: true);
            return null;
        }
    }

    public void RecordFailure(string address)
    {
        lock (_gate)
        {
            var now = clock.GetUtcNow();
            Prune(now);
            if (!_byAddress.TryGetValue(address, out var failures))
            {
                failures = new Queue<DateTimeOffset>();
                _byAddress[address] = failures;
            }
            failures.Enqueue(now);
            _everywhere.Enqueue(now);
        }
    }

    /// <summary>The right password clears that address's wrong ones.</summary>
    public void RecordSuccess(string address)
    {
        lock (_gate) _byAddress.Remove(address);
    }

    /// <summary>
    /// The address a sign-in comes from, after Caddy's forwarded headers. An IPv6 address counts
    /// as its /64, because one home or phone line gets a whole /64 and can pick any address in it.
    /// </summary>
    public static string AddressOf(HttpContext http)
    {
        var ip = http.Connection.RemoteIpAddress;
        if (ip is null) return "unknown";
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (ip.AddressFamily != AddressFamily.InterNetworkV6) return ip.ToString();
        var bytes = ip.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return new IPAddress(bytes) + "/64";
    }

    private void Prune(DateTimeOffset now)
    {
        var cutoff = now - Window;
        while (_everywhere.Count > 0 && _everywhere.Peek() <= cutoff) _everywhere.Dequeue();
        foreach (var (address, failures) in _byAddress)
        {
            while (failures.Count > 0 && failures.Peek() <= cutoff) failures.Dequeue();
            if (failures.Count == 0) _byAddress.Remove(address);
        }
    }
}

/// <summary>A paused sign-in: how long is left, and whether it's every new device or just this address.</summary>
public sealed record SignInPause(TimeSpan Left, bool Everywhere)
{
    public int Minutes => Math.Max(1, (int)Math.Ceiling(Left.TotalMinutes));
}
