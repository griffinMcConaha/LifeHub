using System.Globalization;
using System.Text.Json;
using LifeHub.Core.Cavs;

namespace LifeHub.Infrastructure.Cavs;

/// <summary>
/// Reads the Cavs' home games out of the NBA's public season schedule (scheduleLeagueV2.json):
/// leagueSchedule.gameDates[].games[], each with gameId, gameDateTimeUTC, homeTeam, awayTeam and arena.
/// Anything it can't read is skipped rather than failing the whole schedule.
/// </summary>
public static class NbaScheduleParser
{
    public const long CavaliersTeamId = 1610612739;
    public const string CavaliersCode = "CLE";

    public static IReadOnlyList<ScheduledGame> CavsHomeGames(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("leagueSchedule", out var schedule)
            || !schedule.TryGetProperty("gameDates", out var dates) || dates.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("The schedule has no leagueSchedule.gameDates list.");
        }

        var games = new List<ScheduledGame>();
        foreach (var date in dates.EnumerateArray())
        {
            if (!date.TryGetProperty("games", out var list) || list.ValueKind != JsonValueKind.Array) continue;
            foreach (var g in list.EnumerateArray())
            {
                if (Read(g) is { } game) games.Add(game);
            }
        }
        return [.. games.DistinctBy(g => g.NbaGameId).OrderBy(g => g.TipOffUtc)];
    }

    private static ScheduledGame? Read(JsonElement g)
    {
        if (!g.TryGetProperty("homeTeam", out var home) || !IsCavs(home)) return null;
        if (!g.TryGetProperty("awayTeam", out var away)) return null;
        // A Cavs "home" game played abroad isn't at Rocket Arena, so the plan doesn't cover it.
        if (Bool(g, "isNeutral")) return null;
        var city = Text(g, "arenaCity");
        if (city is not null && !city.Equals("Cleveland", StringComparison.OrdinalIgnoreCase)) return null;

        var id = Text(g, "gameId");
        if (string.IsNullOrWhiteSpace(id)) return null;
        if (!DateTime.TryParse(Text(g, "gameDateTimeUTC"), CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var tip))
        {
            return null;
        }

        var status = Text(g, "gameStatusText") ?? "";
        var tbd = status.Contains("TBD", StringComparison.OrdinalIgnoreCase);
        if (tbd) tip = SevenPmEastern(DateOnly.FromDateTime(EasternDate(g) ?? tip));

        var opponent = Text(away, "teamName");
        if (string.IsNullOrWhiteSpace(opponent)) opponent = Text(away, "teamCity");
        if (string.IsNullOrWhiteSpace(opponent)) opponent = "To be decided";

        return new ScheduledGame(id.Trim(), DateTime.SpecifyKind(tip, DateTimeKind.Utc), tbd, opponent.Trim(),
            Text(away, "teamTricode")?.Trim() is { Length: > 0 } code ? code : null, Label(g, id));
    }

    private static bool IsCavs(JsonElement team) =>
        (team.TryGetProperty("teamId", out var tid) && tid.ValueKind == JsonValueKind.Number && tid.TryGetInt64(out var n) && n == CavaliersTeamId)
        || string.Equals(Text(team, "teamTricode"), CavaliersCode, StringComparison.OrdinalIgnoreCase);

    /// <summary>"Preseason" from the id's 001 prefix, else the schedule's own label (such as "Emirates NBA Cup").</summary>
    private static string? Label(JsonElement g, string id)
    {
        if (id.StartsWith("001", StringComparison.Ordinal)) return "Preseason";
        var label = Text(g, "gameLabel");
        return string.IsNullOrWhiteSpace(label) ? null : label.Trim();
    }

    /// <summary>The game's date as the league gives it in Eastern time ("gameDateEst"), when it does.</summary>
    private static DateTime? EasternDate(JsonElement g) =>
        DateTime.TryParse(Text(g, "gameDateEst"), CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d) ? d.Date : null;

    /// <summary>An unset time: the date at a usual 7 PM Eastern tip, until the league sets it.</summary>
    private static DateTime SevenPmEastern(DateOnly day) =>
        TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(new TimeOnly(19, 0)), Eastern());

    private static TimeZoneInfo Eastern()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("America/New_York"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time"); }
    }

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool Bool(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
}
