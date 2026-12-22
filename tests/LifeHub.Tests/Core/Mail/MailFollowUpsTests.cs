using LifeHub.Core.Mail;

namespace LifeHub.Tests.Core.Mail;

public sealed class MailFollowUpsTests
{
    private const string Me = "griffin@example.com";
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 18, 0, 0, TimeSpan.Zero);
    private static readonly HashSet<string> None = [];

    private static MailMessage In(string id, double daysAgo, string from, string name, string subject, string text) =>
        new(id, Now.AddDays(-daysAgo), from, name, subject, text);

    private static MailMessage Out(string id, double daysAgo, string subject, string text) =>
        new(id, Now.AddDays(-daysAgo), Me, "Griffin", subject, text);

    [Fact]
    public void A_question_from_a_person_with_no_reply_is_waiting_on_you()
    {
        MailMessage[] inbox = [In("1", 2, "dana@example.com", "Dana", "Saturday plans", "Hey! Are you free Saturday afternoon? We could grab lunch.")];
        var f = Assert.Single(MailFollowUps.Find(inbox, [], Me, Now, None));
        Assert.Equal((FollowUpKind.Reply, "Dana", "Saturday plans", "Are you free Saturday afternoon?"), (f.Kind, f.Who, f.Subject, f.Ask));
        Assert.Equal("Reply to Dana: Saturday plans", f.TaskTitle);
    }

    [Fact]
    public void Answered_fresh_robot_and_plain_mail_are_left_out()
    {
        MailMessage[] inbox =
        [
            In("1", 2, "dana@example.com", "Dana", "Saturday plans", "Can you make it Saturday?"),
            In("2", 0.2, "sam@example.com", "Sam", "Quick one", "Could you send the photos?"),
            In("3", 3, "no-reply@shop.example", "Shop", "Rate your order", "How did we do?"),
            In("4", 3, "alex@example.com", "Alex", "Photos", "Here are the photos from the weekend."),
        ];
        MailMessage[] sent = [Out("5", 1, "Re: Saturday plans", "Yes, see you there.")];
        Assert.Empty(MailFollowUps.Find(inbox, sent, Me, Now, None));
    }

    [Fact]
    public void A_question_you_sent_with_no_answer_after_three_days_is_a_nudge()
    {
        MailMessage[] sent =
        [
            Out("1", 5, "Address change", "Hi, could you confirm my new address is on file?"),
            Out("2", 1, "Lease", "Can you send the lease?"),
            Out("3", 6, "Thanks", "Thanks for dinner!"),
            Out("4", 6, "Tickets", "Do you have the tickets?"),
        ];
        MailMessage[] inbox = [In("5", 2, "pat@example.com", "Pat", "RE: Tickets", "Yes, I have them.")];

        var f = Assert.Single(MailFollowUps.Find(inbox, sent, Me, Now, None));
        Assert.Equal((FollowUpKind.Nudge, "Address change"), (f.Kind, f.Subject));
        Assert.Equal("Follow up on \u201cAddress change\u201d", f.TaskTitle);
    }

    [Fact]
    public void Quoted_text_doesnt_count_as_an_ask_and_hidden_ones_stay_hidden()
    {
        var quoted = "Sounds good, talk soon.\n\nOn Mon, Dec 14, 2026 at 9:00 AM Griffin <griffin@example.com> wrote:\n> Can you send it?";
        MailMessage[] inbox =
        [
            In("1", 2, "dana@example.com", "Dana", "Re: Draft", quoted),
            In("2", 2, "sam@example.com", "Sam", "Lunch", "Let me know which day works."),
        ];
        Assert.Equal(["2"], MailFollowUps.Find(inbox, [], Me, Now, None).Select(f => f.MessageId));
        Assert.Empty(MailFollowUps.Find(inbox, [], Me, Now, new HashSet<string> { "2" }));
    }

    [Fact]
    public void Topics_ignore_reply_and_forward_prefixes()
    {
        Assert.Equal("saturday plans", MailFollowUps.Topic("RE: Fwd:  Saturday   plans"));
        Assert.Equal("saturday plans", MailFollowUps.Topic("Re[2]: Saturday plans"));
        Assert.Null(MailFollowUps.AskIn("Thanks, all good."));
        Assert.Null(MailFollowUps.AskIn(""));
    }
}
