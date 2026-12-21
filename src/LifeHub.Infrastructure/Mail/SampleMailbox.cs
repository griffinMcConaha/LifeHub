using LifeHub.Core.Mail;

namespace LifeHub.Infrastructure.Mail;

/// <summary>No mailbox set up: every search says so, and features that read mail stay quiet.</summary>
public sealed class NoMailbox : IMailbox
{
    public bool IsConfigured => false;
    public string Name => "Not set up";

    public Task<MailReadResult> SearchAsync(string gmailQuery, int max, CancellationToken cancellationToken) =>
        Task.FromResult(MailReadResult.Failed("Mail isn't set up."));
}

/// <summary>
/// Made-up receipts and bills for the demo and tests, dated from the clock so they always look
/// recent. The query is ignored; every sample is a money mail of one kind or another.
/// </summary>
public sealed class SampleMailbox(TimeProvider clock) : IMailbox
{
    public bool IsConfigured => true;
    public string Name => "Sample mail";

    public Task<MailReadResult> SearchAsync(string gmailQuery, int max, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        MailMessage M(string id, int daysAgo, string from, string name, string subject, string text) =>
            new(id, now.AddDays(-daysAgo).AddHours(-2), from, name, subject, text);
        var due = DateOnly.FromDateTime(now.AddDays(12).Date).ToString("MMMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture);
        IReadOnlyList<MailMessage> all =
        [
            M("<sample-1@lifehub.demo>", 0, "receipts@harborcoffee.example", "Harbor Coffee", "Your Harbor Coffee receipt",
                "Thanks for your order.\nLatte 1 $5.25\nMuffin 1 $3.50\nSubtotal $8.75\nTax $0.70\nTotal $9.45\nPaid with Apple Card"),
            M("<sample-2@lifehub.demo>", 1, "orders@pinebooks.example", "Pine Street Books", "Order confirmation",
                "We've got your order.\nThe Left Hand of Darkness $17.99\nShipping $0.00\nOrder total: $19.43"),
            M("<sample-3@lifehub.demo>", 2, "venmo@venmo.com", "Venmo", "Sam paid you $24.00", "Sam paid you $24.00\nPizza night"),
            M("<sample-4@lifehub.demo>", 3, "billing@lakeshoreelectric.example", "Lakeshore Electric", "Your electric bill is ready",
                $"Your bill for this month is ready.\nAmount due: $71.40\nDue date: {due}\nAutoPay is on."),
            M("<sample-5@lifehub.demo>", 4, "no-reply@paystatements.example", "Pay Statements", "New Pay Statement Available",
                "A new pay statement is available from Example Employer, Inc. Sign in to view it."),
            M("<sample-6@lifehub.demo>", 1, "deals@harborcoffee.example", "Harbor Coffee", "20% off your next latte", "Save on your next order. Total savings up to $5.00"),
        ];
        return Task.FromResult(new MailReadResult([.. all.Take(max)], null));
    }
}
