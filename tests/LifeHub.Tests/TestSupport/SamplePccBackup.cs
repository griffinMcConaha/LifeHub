namespace LifeHub.Tests.TestSupport;

/// <summary>
/// A made-up Command Center backup in the same shape as the real one: Airtable columns, " [sel…]"
/// select values and " [rec…]" links. No real data.
/// </summary>
public static class SamplePccBackup
{
    private static IReadOnlyList<string> R(params string[] cells) => cells;

    public static IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>> Tabs { get; } = new Dictionary<string, IReadOnlyList<IReadOnlyList<string>>>
    {
        ["PCC - Actions"] =
        [
            R("_Record ID", "_Created Time", "Action", "Area", "Status", "Priority", "Due Date", "Source", "Link", "Notes", "Completed Date", "Waiting On", "Today Candidate Score", "Focus Date"),
            R("recAAAAAAAAAAAAA1", "2026-08-13T16:32:39.000Z", "Set up the planner", "Personal Admin [seldaQZMtv29e3l7t]", "Done [sel0PWyXDAhWOSFrQ]", "Top 3 [selKHjoTcCwQsBaAP]", "2026-08-14", "Airtable [selKK]", "", "Done early.", "2026-08-13", "", "-999", ""),
            R("recAAAAAAAAAAAAA2", "2026-08-13T21:08:49.000Z", "Pick one build idea", "Projects [selPip50Lou6YjsjL]", "Next [selUq0uhMxSiBcD06]", "High [sel73PxjyC6kD1L9g]", "2026-08-17", "", "https://example.com/x", "", "", "", "92", "2026-08-23"),
            R("recAAAAAAAAAAAAA3", "2026-08-14T10:00:00.000Z", "Call the insurer", "Money [sel13Yqigh1xrmc6P]", "Inbox [selY5FMQ6At9hVhKa]", "Medium [selMhM7ZsJ8OjejNx]", "", "", "", "", "", "", "", ""),
            R("recAAAAAAAAAAAAA4", "2026-08-14T10:00:00.000Z", "Practice interview questions", "Career [selCiK0QwUD4NVb2n]", "Scheduled [selvkH8U70gewudwh]", "Normal [selq7kK51Sav3Wt8j]", "", "", "", "", "", "", "", "2026-08-20"),
        ],
        ["PCC - Projects"] =
        [
            R("_Record ID", "_Created Time", "Project", "Area", "Status", "Outcome", "Next Milestone", "Target Date", "Progress", "Repository URL", "Drive Folder URL", "Notes", "Priority", "Project Type", "Estimated Effort"),
            R("recPPPPPPPPPPPPP1", "2026-08-13T16:32:40.000Z", "Practice Lab", "Portfolio [selwcbqnlwGgNwrUE]", "Active [selfwHaArbxWhqgQu]", "A small study app.", "Design the schemas.", "2026-10-01", "40%", "", "", "", "High [sel22emMbeLLULxPf]", "Personal tool [selMGGKT9XwblIwnE]", "Medium [selsX]"),
            R("recPPPPPPPPPPPPP2", "2026-08-13T20:55:44.000Z", "Podcast lineup", "Personal [sel7WES1B8MKp8bWx]", "Someday [selNVSo7axTl6TUts]", "", "", "", "0%", "", "", "", "Unranked [selkIYQd8PWoWLSVv]", "", ""),
        ],
        ["PCC - Project Steps"] =
        [
            R("_Record ID", "_Created Time", "Step", "Project", "Phase", "Sequence", "Status", "Priority", "Deliverable", "Estimated Hours"),
            R("recSSSSSSSSSSSSS1", "2026-08-13T21:06:16.000Z", "Define the scope", "Practice Lab [recPPPPPPPPPPPPP1]", "Define [seldq3r1xBtpjRz1Z]", "1.", "Done [sel0Z]", "High [selgU0IG1NRpBBj14]", "A one-page scope.", "1."),
            R("recSSSSSSSSSSSSS2", "2026-08-13T21:06:17.000Z", "Design the schemas", "Practice Lab [recPPPPPPPPPPPPP1]", "Design [selfJGGtUBbxiSoFt]", "2.", "In progress [selH2HxDHurw2vd6v]", "High [selgU0IG1NRpBBj14]", "Typed schemas.", "3."),
            R("recSSSSSSSSSSSSS3", "2026-08-13T21:06:19.000Z", "Ship a beta", "Practice Lab [recPPPPPPPPPPPPP1]", "Launch [selVxsJ7Rn9XrtJl9]", "6.", "Backlog [sel0ZWkdLJLQATUph]", "Medium [selLfwUBHfSAiam0d]", "", "10."),
            R("recSSSSSSSSSSSSS4", "2026-08-13T21:06:19.000Z", "Orphan step", "", "Build [selK5]", "1.", "Backlog [sel0Z]", "", "", ""),
        ],
        ["PCC - Goals"] =
        [
            R("_Record ID", "_Created Time", "Goal", "Area", "Cadence", "Direction", "Target", "Current", "Unit", "Due Date"),
            R("recGGGGGGGGGGGGG1", "2026-08-13T16:32:46.000Z", "Weekly personal review", "Personal [selK4FmXCQni5KsSP]", "Weekly [selB1bHw1x2BDMw8U]", "At least [sel9gaKADOnHrHmZy]", "1.", "0.", "review"),
            R("recGGGGGGGGGGGGG2", "2026-08-13T16:32:46.000Z", "Choose today's Top 3", "Personal [selK4FmXCQni5KsSP]", "Daily [selAWbhcTTSflsUOY]", "Exactly [sell3Zxo6cEXQ9Bt5]", "3.", "0.", "actions"),
        ],
        ["PCC - Daily Schedule"] =
        [
            R("_Record ID", "_Created Time", "Block", "Date", "Start", "End", "Area", "Block Type", "Focus / Outcome", "Status", "Energy Needed"),
            R("recBBBBBBBBBBBBB1", "2026-08-13T16:34:51.000Z", "Breakfast", "2026-08-14", "2026-08-14T13:00:00.000Z", "2026-08-14T13:30:00.000Z", "Personal [selicy4vWkbF0817K]", "Anchor [selE4N6gFz16LJlbr]", "Eat and plan the day.", "Planned [selmjoSHEnxDS7A69]", "Low [selpBx1mp2xD5fMPo]"),
            R("recBBBBBBBBBBBBB2", "2026-08-13T16:34:51.000Z", "Study block", "2026-08-14", "2026-08-14T15:00:00.000Z", "2026-08-14T16:30:00.000Z", "Learning [selOIna6YGYJDHvZK]", "Deep work [selZ48ixWf3wSAMDg]", "One chapter.", "Planned [selmjoSHEnxDS7A69]", "High [sel1osSrpAWZZF1FH]"),
            R("recBBBBBBBBBBBBB3", "2026-08-13T16:34:51.000Z", "Broken block", "2026-08-14", "", "", "", "", "", "", ""),
        ],
        ["PCC - Health & Energy"] =
        [
            R("_Record ID", "_Created Time", "Check-in", "Date", "Sleep Hours", "Sleep Quality", "Energy", "Mood", "Movement Minutes", "Workout", "Capacity"),
            R("recHHHHHHHHHHHHH1", "2026-08-15T12:00:00.000Z", "Aug 15", "2026-08-15", "7.5", "4", "3", "4", "30", "Walk", ""),
        ],
        ["PCC - Waiting On"] =
        [
            R("Record ID", "Created Time", "Waiting On", "Area", "Status", "Counterparty", "Started Date", "Expected By", "Follow-Up Date", "Priority", "Related Actions", "Source", "Link", "Last Checked", "Resolved Date", "Notes"),
            R("recWWWWWWWWWWWWW1", "2026-08-16T10:00:00.000Z", "Deposit refund", "Money [selMoney1234567]", "Waiting [selWait12345678]", "Landlord", "2026-08-10", "2026-08-30", "2026-08-24", "High [selgU0IG1NRpBBj14]", "", "", "https://example.com/lease", "", "", "Sent the forwarding address."),
            R("recWWWWWWWWWWWWW2", "2026-08-16T10:00:00.000Z", "Insurance card", "Admin [selAdmin1234567]", "Resolved [selResolved1234]", "Insurer", "2026-08-01", "", "", "", "", "", "", "", "2026-08-12", ""),
        ],
        ["PCC - Decision Log"] =
        [
            R("Record ID", "Created Time", "Decision", "Area", "Status", "Decision Date", "Rule / Preference", "Applies To", "Source", "Confidence", "Review Date", "Supersedes", "Link", "Notes"),
            R("recDDDDDDDDDDDDD1", "2026-08-16T04:22:43.000Z", "Keep the daily list to three", "System [selSystem123456]", "Active [selActive123456]", "2026-08-16", "Pick three things a day; the rest waits.", "Today page; Actions", "User confirmed [selUser12345678]", "Confirmed [selConfirmed123]", "2026-11-16", "", "", "Priority is importance; the three are today's choice."),
            R("recDDDDDDDDDDDDD2", "2026-08-15T19:47:33.000Z", "Old budgeting rule", "Money [selMoney1234567]", "Superseded [selSuperseded12]", "", "", "", "", "", "", "", "https://example.com/rule", ""),
        ],
    };
}
