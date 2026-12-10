using LifeHub.Core.MediaVault.Entities;

namespace LifeHub.Core.MediaVault.Services;

/// <summary>A copy that's out, or was, with what it is and how long it's been gone.</summary>
public sealed record LoanView(
    int LoanId,
    int CopyId,
    string GroupKey,
    string Title,
    string Artist,
    string Borrower,
    DateOnly LentOn,
    DateOnly? DueBack,
    DateOnly? ReturnedOn,
    int DaysOut,
    bool Overdue)
{
    public bool IsOut => ReturnedOn is null;
}

/// <summary>
/// Records lent out (decision 049). A loan is open until it's marked returned. Overdue means the
/// back-by day has passed; a loan with no back-by day is never overdue, only listed.
/// </summary>
public static class Loans
{
    /// <summary>Choices for "back by", in days from the day it was lent.</summary>
    public static readonly IReadOnlyList<(int? Days, string Label)> BackBy =
        [(null, "No date"), (14, "In 2 weeks"), (30, "In a month"), (60, "In 2 months"), (90, "In 3 months")];

    public const int MaxBorrowerLength = 200;

    public static string? CleanBorrower(string? name)
    {
        var n = name?.Trim();
        if (string.IsNullOrEmpty(n)) return null;
        return n.Length > MaxBorrowerLength ? n[..MaxBorrowerLength] : n;
    }

    public static LoanView View(CopyLoan loan, Release release, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(loan);
        ArgumentNullException.ThrowIfNull(release);
        var end = loan.ReturnedOn ?? today;
        return new LoanView(loan.Id, loan.CopyId, release.GroupKey, release.Title, release.ArtistDisplay, loan.Borrower,
            loan.LentOn, loan.DueBack, loan.ReturnedOn, Math.Max(0, end.DayNumber - loan.LentOn.DayNumber),
            loan.IsOut && loan.DueBack is { } due && due < today);
    }

    /// <summary>Everything out now: overdue first (longest overdue first), then the longest gone.</summary>
    public static IReadOnlyList<LoanView> Out(IEnumerable<Release> releases, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(releases);
        return [.. releases
            .SelectMany(r => r.Copies.SelectMany(c => c.Loans.Where(l => l.IsOut).Select(l => View(l, r, today))))
            .OrderBy(v => v.Overdue ? 0 : 1)
            .ThenBy(v => v.DueBack ?? DateOnly.MaxValue)
            .ThenBy(v => v.LentOn)
            .ThenBy(v => v.Title, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>Loans already back, most recent return first.</summary>
    public static IReadOnlyList<LoanView> Returned(IEnumerable<Release> releases, DateOnly today, int take = 20)
    {
        ArgumentNullException.ThrowIfNull(releases);
        return [.. releases
            .SelectMany(r => r.Copies.SelectMany(c => c.Loans.Where(l => !l.IsOut).Select(l => View(l, r, today))))
            .OrderByDescending(v => v.ReturnedOn)
            .ThenByDescending(v => v.LoanId)
            .Take(take)];
    }

    /// <summary>Who has how many, for the People page: names matched by full or first name.</summary>
    public static int HeldBy(IEnumerable<LoanView> outNow, string personName) =>
        outNow.Count(v => v.IsOut && SamePerson(v.Borrower, personName));

    /// <summary>"Dana" matches "Dana Lee", the same rule as Waiting On (decision 046).</summary>
    public static bool SamePerson(string borrower, string name)
    {
        var a = borrower.Trim();
        var b = name.Trim();
        if (a.Length == 0 || b.Length == 0) return false;
        if (string.Equals(a, b, StringComparison.CurrentCultureIgnoreCase)) return true;
        var first = b.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
        return string.Equals(a, first, StringComparison.CurrentCultureIgnoreCase);
    }

    /// <summary>"Since Oct 3", "back by Nov 3", "was due back Nov 3": the short line under a loan.</summary>
    public static string Status(LoanView v, DateOnly today)
    {
        var us = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        string Day(DateOnly d) => d.Year == today.Year ? d.ToString("MMM d", us) : d.ToString("MMM d, yyyy", us);
        if (!v.IsOut) return $"Lent {Day(v.LentOn)}, back {Day(v.ReturnedOn!.Value)}";
        var since = $"Since {Day(v.LentOn)}";
        if (v.DueBack is not { } due) return since;
        if (v.Overdue) return $"{since}, was due back {Day(due)}";
        return due == today ? $"{since}, back by today" : $"{since}, back by {Day(due)}";
    }
}
