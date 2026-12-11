using System.Globalization;
using System.Security.Cryptography;
using LifeHub.Core.MediaVault.Streaming;
using LifeHub.Core.Platform;
using LifeHub.Infrastructure.MediaVault.External;
using LifeHub.Infrastructure.Platform;
using Microsoft.AspNetCore.DataProtection;

namespace LifeHub.Infrastructure.MediaVault.Streaming;

/// <summary>
/// The one connected Spotify account. Only the refresh token is kept, encrypted with ASP.NET
/// Data Protection (the same key ring as sign-in cookies); access tokens live in memory for
/// their hour (decision 041).
/// </summary>
public sealed class SpotifyAccount(ISpotifyClient spotify, PlatformSettings settings, IDataProtectionProvider protection, TimeProvider clock)
{
    private const string StatePurpose = "LifeHub.Spotify.ConnectState";
    private const string TokenPurpose = "LifeHub.Spotify.RefreshToken";
    private static readonly TimeSpan StateLifetime = TimeSpan.FromMinutes(10);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private SpotifyTokens? _current;

    public bool IsConfigured => spotify.IsConfigured;

    public async Task<bool> IsConnectedAsync(CancellationToken cancellationToken = default) =>
        await settings.GetAsync(SettingKeys.SpotifyRefreshToken, cancellationToken) is not null;

    /// <summary>A signed, time-limited state value for the authorize redirect, so a callback can't be forged or replayed later.</summary>
    public string CreateState()
    {
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        return protection.CreateProtector(StatePurpose).ToTimeLimitedDataProtector().Protect("connect:" + nonce, StateLifetime);
    }

    public bool IsValidState(string? state)
    {
        if (string.IsNullOrEmpty(state)) return false;
        try
        {
            return protection.CreateProtector(StatePurpose).ToTimeLimitedDataProtector().Unprotect(state).StartsWith("connect:", StringComparison.Ordinal);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    /// <summary>Finishes the connect flow with the code Spotify sent back.</summary>
    public async Task ConnectAsync(string code, Uri redirectUri, CancellationToken cancellationToken = default)
    {
        var tokens = await spotify.ExchangeCodeAsync(code, redirectUri, cancellationToken);
        if (tokens.RefreshToken is null) throw new SpotifyApiException(System.Net.HttpStatusCode.BadGateway, "Spotify sent no refresh token.");
        await SaveRefreshTokenAsync(tokens.RefreshToken, cancellationToken);
        _current = tokens;
        var name = await spotify.DisplayNameAsync(tokens.AccessToken, cancellationToken);
        if (!string.IsNullOrWhiteSpace(name)) await settings.SetAsync(SettingKeys.SpotifyAccountName, name, cancellationToken);
        await settings.SetAsync(SettingKeys.SpotifyConnectedAt, Stamp(), cancellationToken);
        await settings.DeleteAsync(SettingKeys.SpotifyStatus, cancellationToken);
    }

    /// <summary>Forgets the account. What was already synced stays.</summary>
    public async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        _current = null;
        foreach (var key in new[] { SettingKeys.SpotifyRefreshToken, SettingKeys.SpotifyAccountName, SettingKeys.SpotifyConnectedAt, SettingKeys.SpotifyStatus })
        {
            await settings.DeleteAsync(key, cancellationToken);
        }
    }

    /// <summary>A current access token, refreshed when needed; null when not connected.</summary>
    public async Task<string?> AccessTokenAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_current is { } t && t.ExpiresAtUtc > clock.GetUtcNow().UtcDateTime) return t.AccessToken;
            var stored = await settings.GetAsync(SettingKeys.SpotifyRefreshToken, cancellationToken);
            if (stored is null) return null;
            string refresh;
            try
            {
                refresh = protection.CreateProtector(TokenPurpose).Unprotect(stored);
            }
            catch (CryptographicException)
            {
                // The key ring was lost (a new volume): the token can't be read, so connect again.
                await DisconnectAsync(cancellationToken);
                await settings.SetAsync(SettingKeys.SpotifyStatus, "LifeHub's keys changed, so Spotify needs connecting again.", cancellationToken);
                return null;
            }
            try
            {
                _current = await spotify.RefreshAsync(refresh, cancellationToken);
            }
            catch (SpotifyApiException ex) when (ex.Unauthorized)
            {
                // Revoked on Spotify's side (or the app's secret changed).
                await DisconnectAsync(cancellationToken);
                await settings.SetAsync(SettingKeys.SpotifyStatus, "Spotify no longer accepts LifeHub's sign-in. Connect again to keep syncing.", cancellationToken);
                return null;
            }
            if (_current.RefreshToken is { } rotated && rotated != refresh) await SaveRefreshTokenAsync(rotated, cancellationToken);
            return _current.AccessToken;
        }
        finally
        {
            _gate.Release();
        }
    }

    private Task SaveRefreshTokenAsync(string token, CancellationToken cancellationToken) =>
        settings.SetAsync(SettingKeys.SpotifyRefreshToken, protection.CreateProtector(TokenPurpose).Protect(token), cancellationToken);

    private string Stamp() => clock.GetUtcNow().UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
}
