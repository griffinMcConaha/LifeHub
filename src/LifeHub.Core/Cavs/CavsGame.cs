namespace LifeHub.Core.Cavs;

/// <summary>What the owner means to do with a game in their plan.</summary>
public enum GamePlan
{
    /// <summary>Not decided yet. A plan game starts here.</summary>
    NotSure,
    Going,
    CantMake,
    /// <summary>Swapped on the ticket exchange into another game.</summary>
    Swapped,
    /// <summary>Gave the tickets away, sold them or let them go.</summary>
    PassedOn,
}

/// <summary>
/// One Cavs home game. Games read from the NBA schedule carry <see cref="NbaGameId"/> and have their date, time
/// and opponent kept up to date by the sync; <see cref="InPlan"/>, <see cref="Plan"/> and <see cref="Note"/> are
/// the owner's and the sync never touches them. A game the owner adds by hand has no NBA id.
/// </summary>
public class CavsGame
{
    public int Id { get; set; }

    /// <summary>The NBA's game id ("0022600123"), or null for a game added by hand.</summary>
    public string? NbaGameId { get; set; }

    public DateTime TipOffUtc { get; set; }

    /// <summary>The league hasn't set the time yet; <see cref="TipOffUtc"/> holds the date at 7 PM.</summary>
    public bool TimeTbd { get; set; }

    /// <summary>The visiting team's name, such as "Knicks".</summary>
    public string Opponent { get; set; } = "";

    /// <summary>The visiting team's three-letter code, such as "NYK".</summary>
    public string? OpponentCode { get; set; }

    /// <summary>"Preseason", "Emirates NBA Cup" and the like; null for an ordinary game.</summary>
    public string? Label { get; set; }

    /// <summary>Whether the owner's season plan includes this game.</summary>
    public bool InPlan { get; set; }

    public GamePlan Plan { get; set; }

    public string? Note { get; set; }

    /// <summary>When a synced game stopped showing in the schedule (moved or cancelled). Cleared if it comes back.</summary>
    public DateTime? GoneFromScheduleAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}

/// <summary>A Cavs United member event, such as a Chalk Talk or a court day. The owner adds these.</summary>
public class CavsEvent
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public DateTime StartsUtc { get; set; }
    public DateTime? EndsUtc { get; set; }
    public string? Place { get; set; }
    public string? Notes { get; set; }
    public bool Going { get; set; } = true;
    public DateTime CreatedAt { get; set; }
}

/// <summary>A home game as the NBA schedule lists it.</summary>
public sealed record ScheduledGame(string NbaGameId, DateTime TipOffUtc, bool TimeTbd, string Opponent, string? OpponentCode, string? Label);
