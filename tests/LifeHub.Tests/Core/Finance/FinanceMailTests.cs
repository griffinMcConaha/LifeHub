using LifeHub.Core.Finance;
using LifeHub.Core.Mail;

namespace LifeHub.Tests.Core.Finance;

/// <summary>Decision 080: pay, bills and charges read from mail. All mail here is made up.</summary>
public sealed class FinanceMailTests
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.Utc;
    private static readonly DateTimeOffset When = new(2026, 12, 18, 15, 0, 0, TimeSpan.Zero);
    private static readonly string[] Accounts = ["Apple Card", "Capital One Quicksilver •0699", "Primary checking"];

    private static MailMessage Mail(string from, string? name, string subject, string text, string id = "<m1@test>", DateTimeOffset? at = null) =>
        new(id, at ?? When, from, name, subject, text);

    private static MailFinding? Read(MailMessage m) => FinanceMail.Read(m, Accounts, Zone);

    [Fact]
    public void A_receipt_with_a_total_is_a_purchase()
    {
        var f = Read(Mail("one@email.chick-fil-a.example", "Chick-fil-A", "Chick-fil-A® Mobile Ordering Receipt",
            "Order Summary\n| Subtotal | $27.34 |\n| Tax | $0.23 |\n| Total | $27.57 |\nPayment method Apple Pay"));

        Assert.NotNull(f);
        Assert.Equal(MailFindingKind.Purchase, f.Kind);
        Assert.Equal("Chick-fil-A", f.Merchant);
        Assert.Equal(27.57m, f.Amount);
        Assert.Equal(new DateOnly(2026, 12, 18), f.Date);
        Assert.Null(f.Account);
    }

    [Fact]
    public void A_receipt_naming_the_card_instead_of_total_adds_subtotal_and_tax_and_names_the_item()
    {
        var f = Read(Mail("no_reply@email.apple.example", "Apple", "Your receipt from Apple.",
            "Receipt\nDecember 20, 2026\nOrder ID: ABC\nApple Account: someone@example.com\n\nApple Fitness+\nMonthly\n$9.99\nSubtotal\n$9.99\nTax\n$0.67\nApple Card\n$10.66"));

        Assert.NotNull(f);
        Assert.Equal(10.66m, f.Amount);
        Assert.Equal("Apple Fitness+", f.Merchant);
        Assert.Equal("Apple Card", f.Account);
    }

    [Fact]
    public void A_card_payment_is_a_transfer_on_the_matching_account()
    {
        var f = Read(Mail("capitalone@notification.example", "Capital One | Quicksilver", "We've received your payment",
            "Quicksilver Credit Card...0699\nThanks for your payment of $209.32\nPayment amount:\n$209.32\nPosted date:\nDecember 19, 2026"));

        Assert.NotNull(f);
        Assert.Equal(MailFindingKind.CardPayment, f.Kind);
        Assert.Equal(209.32m, f.Amount);
        Assert.Equal("Capital One Quicksilver •0699", f.Account);
        Assert.DoesNotContain("0699", f.Merchant.Replace(f.Account!, "", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Fact]
    public void Venmo_payments_go_both_ways()
    {
        var paid = Read(Mail("venmo@venmo.com", "Venmo", "You paid Patrick $11.00", "You paid Patrick $11.00"));
        var got = Read(Mail("venmo@venmo.com", "Venmo", "Zoe paid you $46.50", "Zoe paid you $46.50"));
        var history = Read(Mail("venmo@venmo.com", "Venmo", "Your November 2026 transaction history", "Your history is ready. Total $5.00"));

        Assert.Equal((MailFindingKind.Purchase, "Venmo • Patrick", 11.00m), (paid!.Kind, paid.Merchant, paid.Amount!.Value));
        Assert.Equal((MailFindingKind.Refund, "Venmo from Zoe", 46.50m), (got!.Kind, got.Merchant, got.Amount!.Value));
        Assert.Null(history);
    }

    [Fact]
    public void A_bill_has_an_amount_and_a_due_date()
    {
        var f = Read(Mail("billing@gas.example", "Columbia Gas", "Your bill is ready", "Your monthly bill is ready.\nAmount due: $93.00\nDue date: January 6, 2027\nAutoPay is on."));

        Assert.NotNull(f);
        Assert.Equal(MailFindingKind.Bill, f.Kind);
        Assert.Equal(93.00m, f.Amount);
        Assert.Equal(new DateOnly(2027, 1, 6), f.DueDate);
    }

    [Fact]
    public void A_pay_statement_notice_names_the_employer_and_has_no_amount()
    {
        var f = Read(Mail("no-reply@paperless.example", "PaperlessEmployee.com", "New Pay Statement Available", "A new pay statement is available from Actalent, Inc. https://example.com/x"));

        Assert.NotNull(f);
        Assert.Equal(MailFindingKind.PayStatement, f.Kind);
        Assert.Equal("Actalent", f.Merchant);
        Assert.Null(f.Amount);
    }

    [Theory]
    [InlineData("$20 Gift Card with $100 Cavs Purchase", "Shop now. Total savings $20.00")]
    [InlineData("Purchase declined: Wrong virtual card", "Total $16.24")]
    [InlineData("Your order has shipped", "Order total: $44.46")]
    [InlineData("Holiday hours", "We're closed Christmas Day.")]
    public void Sales_declines_and_shipping_notices_are_not_charges(string subject, string text)
    {
        Assert.Null(Read(Mail("news@shop.example", "Shop", subject, text)));
    }

    [Fact]
    public void Store_numbers_and_long_digit_runs_never_reach_the_description()
    {
        var f = Read(Mail("orders@shop.example", "Dunkin' #354511", "Your receipt", "Total $7.60"));

        Assert.NotNull(f);
        Assert.Equal("Dunkin'", f.Merchant);
    }

    // ---------------------------------------------------------------- planning against the sheet

    private static FinanceTransaction Tx(int row, DateOnly date, string description, decimal amount, string type = "Expense", string? category = "Dining out", string? notes = null) =>
        new(row, date, description, amount, type, category, "Apple Card", "Want", false, true, new DateOnly(date.Year, date.Month, 1), amount, "Discretionary", notes);

    private static FinanceSnapshot Sheet(params FinanceTransaction[] rows) =>
        FinanceSnapshot.Empty("Test", When) with
        {
            Transactions = rows,
            Rules = [new CategoryRule("Chick-fil-A", "Description", "Expense", "Dining out", "Want", "Discretionary", "High", null)],
        };

    private static MailFinding Finding(string id, MailFindingKind kind, string merchant, decimal? amount, DateOnly date, DateOnly? due = null) =>
        new(id, kind, merchant, amount, date, due, null, merchant);

    private static readonly DateOnly Today = new(2026, 12, 21);

    [Fact]
    public void A_new_charge_is_added_with_the_sheets_own_category_and_a_tag_in_the_notes()
    {
        var f = Finding("<a@x>", MailFindingKind.Purchase, "Chick-fil-A", 27.57m, new DateOnly(2026, 12, 18));

        var plan = FinanceMail.Plan([f], Sheet(Tx(950, new DateOnly(2026, 12, 18), "Dunkin'", 7.60m)), new HashSet<string>(), Today);

        var (_, row) = Assert.Single(plan.ToAdd);
        Assert.Equal(("Expense", "Chick-fil-A", 27.57m, "Dining out", "Want", "Discretionary"), (row.Type, row.Description, row.Amount, row.Category, row.NeedWant, row.BudgetSection));
        Assert.StartsWith(FinanceMail.SourcePrefix, row.Source, StringComparison.Ordinal);
        Assert.Contains(f.Marker, row.Notes, StringComparison.Ordinal);
    }

    [Fact]
    public void A_charge_already_on_the_sheet_from_a_statement_is_not_added_again()
    {
        var f = Finding("<a@x>", MailFindingKind.Purchase, "Chick-fil-A", 27.57m, new DateOnly(2026, 12, 18));

        var plan = FinanceMail.Plan([f], Sheet(Tx(950, new DateOnly(2026, 12, 19), "CHICK-FIL-A #02470", 27.57m)), new HashSet<string>(), Today);

        Assert.Empty(plan.ToAdd);
        Assert.Single(plan.AlreadyInSheet);
    }

    [Fact]
    public void Mail_handled_before_is_not_added_back_after_the_owner_deletes_the_row()
    {
        var f = Finding("<a@x>", MailFindingKind.Purchase, "Harbor Coffee", 9.45m, new DateOnly(2026, 12, 18));

        var plan = FinanceMail.Plan([f], Sheet(), new HashSet<string> { f.Marker }, Today);

        Assert.Empty(plan.ToAdd);
    }

    [Fact]
    public void The_same_receipt_twice_from_one_sender_becomes_one_row_and_without_a_rule_it_waits_for_review()
    {
        var a = Finding("<a@x>", MailFindingKind.Purchase, "Pine Street Books", 19.43m, new DateOnly(2026, 12, 17));
        var b = Finding("<b@x>", MailFindingKind.Purchase, "Pine Street Books", 19.43m, new DateOnly(2026, 12, 18));

        var plan = FinanceMail.Plan([a, b], Sheet(), new HashSet<string>(), Today);

        var (_, row) = Assert.Single(plan.ToAdd);
        Assert.Null(row.Category);
        Assert.Equal("Review", row.NeedWant);
    }

    [Fact]
    public void A_card_payment_is_a_transfer_with_no_category()
    {
        var f = Finding("<a@x>", MailFindingKind.CardPayment, "Capital One Quicksilver •0699", 209.32m, new DateOnly(2026, 12, 19)) with { Account = "Capital One Quicksilver •0699" };

        var row = Assert.Single(FinanceMail.Plan([f], Sheet(), new HashSet<string>(), Today).ToAdd).Row;

        Assert.Equal(("Transfer", null, null, "Capital One Quicksilver •0699"), (row.Type, row.Category, row.NeedWant, row.Account));
    }

    [Fact]
    public void Bills_and_pay_statements_are_shown_not_written()
    {
        var bill = Finding("<b@x>", MailFindingKind.Bill, "Lakeshore Electric", 71.40m, new DateOnly(2026, 12, 18), new DateOnly(2027, 1, 2));
        var pay = Finding("<p@x>", MailFindingKind.PayStatement, "Actalent", null, new DateOnly(2026, 12, 16));
        var paidPay = Finding("<q@x>", MailFindingKind.PayStatement, "Actalent", null, new DateOnly(2026, 12, 9));
        var sheet = Sheet(Tx(940, new DateOnly(2026, 12, 9), "Actalent paycheck", 1160.18m, "Income", null));

        var plan = FinanceMail.Plan([bill, pay, paidPay], sheet, new HashSet<string>(), Today);

        Assert.Empty(plan.ToAdd);
        Assert.Equal("Lakeshore Electric", Assert.Single(plan.BillsNotInSheet).Merchant);
        Assert.Equal(new DateOnly(2026, 12, 16), Assert.Single(plan.PayWithoutDeposit).Date);
    }

    [Fact]
    public void A_bill_already_on_the_sheets_calendar_is_left_out()
    {
        var bill = Finding("<b@x>", MailFindingKind.Bill, "Columbia Gas", 93.00m, new DateOnly(2026, 12, 14), new DateOnly(2027, 1, 6));
        var sheet = Sheet() with { Bills = [new UpcomingBill(48, "Columbia Gas", 93.00m, new DateOnly(2027, 1, 6), "Monthly utility", null, false, "G")] };

        Assert.Empty(FinanceMail.Plan([bill], sheet, new HashSet<string>(), Today).BillsNotInSheet);
    }

    [Fact]
    public void The_sheets_dashboard_tiles_are_read_by_label()
    {
        IReadOnlyList<IReadOnlyList<string>> grid =
        [
            ["Griffin | Financial Dashboard"],
            ["LEFT TO SPEND", "", "", "SPENT SO FAR", "", "", "BILLS DUE · NEXT 30 DAYS", "", "", "CHECKING AFTER BILLS"],
            ["$358", "", "", "$1,962", "", "", "$1,085", "", "", "$375"],
            ["$33/day for the 11 days left", "", "", "$703 under plan", "", "", "5 bills", "", "", "Covers the card bills due"],
        ];

        var figures = BudgetSheet.Figures(grid);

        Assert.Equal(358m, figures.Single(f => f.Label == "Left to spend").Money);
        Assert.Equal("$703 under plan", figures.Single(f => f.Label == "Spent so far").Note);
        Assert.Equal(375m, figures.Single(f => f.Label == "Checking after bills").Money);
        Assert.Equal(1085m, figures.Single(f => f.Label == "Bills due").Money);
    }
}
