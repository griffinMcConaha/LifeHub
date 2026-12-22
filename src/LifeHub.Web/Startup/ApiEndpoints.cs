using System.Globalization;
using Microsoft.AspNetCore.Authorization;

namespace LifeHub.Web.Startup;

/// <summary>A small API for iPhone Shortcuts: what to play, find a record, log a play, reminders, the LifeOS logs, tasks, habits and Apple Health.</summary>
public static partial class ApiEndpoints
{
    public static readonly AuthorizationPolicy Policy = new AuthorizationPolicyBuilder(ApiTokenAuthenticationHandler.SchemeName)
        .RequireAuthenticatedUser()
        .Build();

    public static IEndpointRouteBuilder MapLifeHubApi(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/v1").RequireAuthorization(Policy).DisableAntiforgery();
        MapMusic(api);
        MapReminders(api);
        MapLogs(api);
        MapTasks(api);
        MapHealth(api);
        return endpoints;
    }

    private static bool TryDate(string text, out DateOnly date) =>
        DateOnly.TryParseExact(text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    private static string Day(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
