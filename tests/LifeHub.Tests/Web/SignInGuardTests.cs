using System.Net;
using LifeHub.Web.Startup;
using Microsoft.AspNetCore.Http;

namespace LifeHub.Tests.Web;

public sealed class SignInGuardTests
{
    private readonly TestClock _clock = new();
    private readonly SignInGuard _guard;

    public SignInGuardTests() => _guard = new SignInGuard(_clock);

    [Fact]
    public void Five_wrong_passwords_pause_that_address_only()
    {
        for (var i = 0; i < SignInGuard.FailuresPerAddress - 1; i++) _guard.RecordFailure("203.0.113.7");
        Assert.Null(_guard.Check("203.0.113.7", knownDevice: false));

        _guard.RecordFailure("203.0.113.7");
        var pause = _guard.Check("203.0.113.7", knownDevice: false);
        Assert.NotNull(pause);
        Assert.False(pause.Everywhere);
        Assert.Equal(15, pause.Minutes);

        Assert.Null(_guard.Check("198.51.100.20", knownDevice: false));
        Assert.Null(_guard.Check("203.0.113.7", knownDevice: true));
    }

    [Fact]
    public void A_pause_ends_when_the_wrong_passwords_are_15_minutes_old()
    {
        for (var i = 0; i < SignInGuard.FailuresPerAddress; i++) _guard.RecordFailure("203.0.113.7");

        _clock.Now += TimeSpan.FromMinutes(14);
        Assert.Equal(1, _guard.Check("203.0.113.7", knownDevice: false)?.Minutes);

        _clock.Now += TimeSpan.FromMinutes(1);
        Assert.Null(_guard.Check("203.0.113.7", knownDevice: false));
    }

    [Fact]
    public void The_right_password_clears_that_address()
    {
        for (var i = 0; i < SignInGuard.FailuresPerAddress - 1; i++) _guard.RecordFailure("203.0.113.7");
        _guard.RecordSuccess("203.0.113.7");
        _guard.RecordFailure("203.0.113.7");

        Assert.Null(_guard.Check("203.0.113.7", knownDevice: false));
    }

    [Fact]
    public void A_flood_from_many_addresses_pauses_new_devices_but_never_known_ones()
    {
        for (var i = 0; i < SignInGuard.FailuresEverywhere; i++) _guard.RecordFailure($"203.0.113.{i}");

        var pause = _guard.Check("198.51.100.20", knownDevice: false);
        Assert.NotNull(pause);
        Assert.True(pause.Everywhere);
        Assert.Null(_guard.Check("198.51.100.20", knownDevice: true));

        _clock.Now += SignInGuard.Window;
        Assert.Null(_guard.Check("198.51.100.20", knownDevice: false));
    }

    [Theory]
    [InlineData("203.0.113.7", "203.0.113.7")]
    [InlineData("::ffff:203.0.113.7", "203.0.113.7")]
    [InlineData("2001:db8:1:2:aaaa::1", "2001:db8:1:2::/64")]
    [InlineData("2001:db8:1:2:bbbb:cccc:dddd:eeee", "2001:db8:1:2::/64")]
    public void An_address_is_its_ipv4_address_or_its_ipv6_64(string remote, string expected)
    {
        var http = new DefaultHttpContext();
        http.Connection.RemoteIpAddress = IPAddress.Parse(remote);
        Assert.Equal(expected, SignInGuard.AddressOf(http));
    }

    [Fact]
    public void No_address_is_one_shared_unknown_address() =>
        Assert.Equal("unknown", SignInGuard.AddressOf(new DefaultHttpContext()));

    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
