using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.MediaVault.Library;

/// <summary>Lending copies out and getting them back (decision 049). Each call is its own short unit of work.</summary>
public sealed class LoanService(IDbContextFactory<LifeHubDbContext> dbFactory, TimeProvider clock)
{
    public DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    /// <summary>Lends a copy. Refused if it's already out: mark that loan returned first.</summary>
    public async Task<int> LendAsync(int copyId, string borrower, DateOnly lentOn, DateOnly? dueBack, string? notes = null, CancellationToken ct = default)
    {
        var who = Loans.CleanBorrower(borrower) ?? throw new ArgumentException("Say who has it.", nameof(borrower));
        if (dueBack is { } due && due < lentOn) throw new ArgumentException("The back-by day can't be before the day it was lent.", nameof(dueBack));
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (!await db.Copies.AnyAsync(c => c.Id == copyId, ct)) throw new InvalidOperationException("That copy no longer exists.");
        if (await db.CopyLoans.AnyAsync(l => l.CopyId == copyId && l.ReturnedOn == null, ct))
            throw new InvalidOperationException("This copy is already lent out. Mark it returned first.");
        var loan = new CopyLoan
        {
            CopyId = copyId,
            Borrower = who,
            LentOn = lentOn,
            DueBack = dueBack,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim()[..Math.Min(notes.Trim().Length, 1000)],
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        db.CopyLoans.Add(loan);
        await db.SaveChangesAsync(ct);
        return loan.Id;
    }

    public async Task ReturnAsync(int loanId, DateOnly? returnedOn = null, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var loan = await db.CopyLoans.FirstOrDefaultAsync(l => l.Id == loanId, ct);
        if (loan is null || !loan.IsOut) return;
        var day = returnedOn ?? Today;
        loan.ReturnedOn = day < loan.LentOn ? loan.LentOn : day;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Pushes the back-by day out, for "keep it another month".</summary>
    public async Task ExtendAsync(int loanId, int days, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var loan = await db.CopyLoans.FirstOrDefaultAsync(l => l.Id == loanId, ct);
        if (loan is null || !loan.IsOut) return;
        var from = loan.DueBack is { } d && d > Today ? d : Today;
        loan.DueBack = from.AddDays(days);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Removes a loan entered by mistake. History of real loans is kept by returning them instead.</summary>
    public async Task DeleteAsync(int loanId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.CopyLoans.Where(l => l.Id == loanId).ExecuteDeleteAsync(ct);
    }

    /// <summary>Loans out now and the most recent returns, with what each record is.</summary>
    public async Task<(IReadOnlyList<LoanView> Out, IReadOnlyList<LoanView> Returned)> ListAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var releases = await db.Releases.AsNoTracking().AsSplitQuery()
            .Where(r => r.Copies.Any(c => c.Loans.Any()))
            .Include(r => r.Copies).ThenInclude(c => c.Loans)
            .Include(r => r.Artists).ThenInclude(a => a.Artist)
            .ToListAsync(ct);
        return (Loans.Out(releases, Today), Loans.Returned(releases, Today));
    }

    public async Task<IReadOnlyList<LoanView>> OutAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var releases = await db.Releases.AsNoTracking().AsSplitQuery()
            .Where(r => r.Copies.Any(c => c.Loans.Any(l => l.ReturnedOn == null)))
            .Include(r => r.Copies).ThenInclude(c => c.Loans)
            .Include(r => r.Artists).ThenInclude(a => a.Artist)
            .ToListAsync(ct);
        return Loans.Out(releases, Today);
    }

    /// <summary>Names to suggest: People first, then anyone lent to before.</summary>
    public async Task<IReadOnlyList<string>> BorrowerSuggestionsAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var people = await db.Connections.Where(c => !c.Archived).Select(c => c.Name).ToListAsync(ct);
        var past = await db.CopyLoans.Select(l => l.Borrower).Distinct().ToListAsync(ct);
        return [.. people.OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)
            .Concat(past.Where(p => !people.Any(n => Loans.SamePerson(p, n))).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase))
            .Distinct(StringComparer.CurrentCultureIgnoreCase)];
    }
}
