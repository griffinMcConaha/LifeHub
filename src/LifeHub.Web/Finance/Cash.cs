using System.Globalization;

namespace LifeHub.Web.Finance;

/// <summary>
/// How money reads on the Finance pages. Money in carries a plus (and is shown green next to it);
/// money out is plain text with a true minus sign. Red is kept for problems.
/// </summary>
public static class Cash
{
    private static readonly CultureInfo Us = CultureInfo.InvariantCulture;

    public static string Amount(decimal value) => (value < 0 ? "−$" : "$") + Math.Abs(value).ToString("N2", Us);

    public static string Whole(decimal value) => (value < 0 ? "−$" : "$") + Math.Abs(Math.Round(value)).ToString("N0", Us);

    /// <summary>A transaction amount: "+$983.00" for money in, "−$64.18" for money out.</summary>
    public static string Signed(decimal amount, bool moneyIn) => (moneyIn ? "+$" : "−$") + Math.Abs(amount).ToString("N2", Us);

    /// <summary>A change between two figures: always signed, so the direction never rests on colour.</summary>
    public static string Change(decimal value) => (value >= 0 ? "+$" : "−$") + Math.Abs(Math.Round(value)).ToString("N0", Us);

    public static string Date(DateOnly date, DateOnly today) =>
        date.Year == today.Year ? date.ToString("MMM d", Us) : date.ToString("MMM d, yyyy", Us);

    public static string Month(DateOnly month) => month.ToString("MMMM yyyy", Us);

    /// <summary>"Today", "Tomorrow", "In 3 days", "2 days late".</summary>
    public static string DueIn(DateOnly due, DateOnly today)
    {
        var days = due.DayNumber - today.DayNumber;
        return days switch
        {
            0 => "Due today",
            1 => "Due tomorrow",
            > 1 => $"Due in {days} days",
            -1 => "1 day late",
            _ => $"{-days} days late",
        };
    }

    /// <summary>Today where the owner is: the server's time zone (set TZ in the container).</summary>
    public static DateOnly Today(TimeProvider clock) => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
}
