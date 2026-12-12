using LifeHub.Core.MediaVault.Services;

namespace LifeHub.Tests.Core.MediaVault;

public class RunoutMatcherTests
{
    [Theory]
    [InlineData("st-a-791234 a·1", "STA791234A1")]
    [InlineData("ST/A/791234.A1", "STA791234A1")]
    [InlineData("  SH 2 – 115 ", "SH2115")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Normalize_uppercases_and_drops_spaces_hyphens_slashes_dots_and_middle_dots(string? input, string expected) =>
        Assert.Equal(expected, RunoutMatcher.Normalize(input));

    [Fact]
    public void Same_text_with_different_punctuation_matches()
    {
        Assert.Equal(RunoutMatchLevel.Matches, RunoutMatcher.Compare("ST-A-791234-A1", "st a 791234 a1"));
    }

    [Fact]
    public void Hand_etched_extras_make_a_reading_close_not_a_match()
    {
        // Discogs lists the stamped matrix plus the hand-etched mastering credit.
        const string onFile = "ST-A-791234-A1 STERLING RL";
        Assert.Equal(RunoutMatchLevel.Close, RunoutMatcher.Compare("ST-A-791234-A1", onFile));
        Assert.Equal(RunoutMatchLevel.Matches, RunoutMatcher.Compare("STA791234A1 sterling rl", onFile));
    }

    [Fact]
    public void Containment_needs_at_least_four_characters()
    {
        Assert.Equal(RunoutMatchLevel.NoMatch, RunoutMatcher.Compare("A1", "ST-A-791234-A1"));
        Assert.Equal(RunoutMatchLevel.Close, RunoutMatcher.Compare("7912", "ST-A-791234-A1"));
    }

    [Fact]
    public void A_few_misread_characters_are_close_not_a_match()
    {
        // Read live by qwen3-vl:2b from a 1600 px photo of "SVBB-1-11307 G24 -K- MASTERED BY CAPITOL".
        const string onFile = "SVBB-1-11307 G24 -K- MASTERED BY CAPITOL";
        Assert.Equal(RunoutMatchLevel.Close, RunoutMatcher.Compare("SVB-1-11307 G24 -K- MSTERED BY CAPITOL", onFile));
        Assert.Equal(RunoutMatchLevel.Close, RunoutMatcher.Compare("SVBB-1-11307 G24 -K- MASTERED BY CAPTIONS", onFile));
        // Too many slips for the length is something else.
        Assert.Equal(RunoutMatchLevel.NoMatch, RunoutMatcher.Compare("SVB-1-11307 G24 -K- MSTERED BY CAPTIONS", "SVBB-1-11307 f6 MASTERED BY CAPITOL"));
    }

    [Fact]
    public void Characters_that_look_alike_in_the_dead_wax_cost_nothing()
    {
        Assert.Equal(0, RunoutMatcher.Slips(RunoutMatcher.Normalize("ST-A-79I234-AI"), RunoutMatcher.Normalize("ST-A-791234-A1 STERLING")));
        Assert.Equal(0, RunoutMatcher.Slips("SV88111307", "SVBB111307G24"));
        Assert.Equal(1, RunoutMatcher.Slips("SVB111307", "SVBB111307"));
    }

    [Fact]
    public void Short_readings_need_to_be_exact()
    {
        // Five characters is too short to forgive a slip: "A1" and "A2" lacquers differ by just that.
        Assert.Equal(RunoutMatchLevel.NoMatch, RunoutMatcher.Compare("7913A", "ST-A-791234-A1"));
    }

    [Fact]
    public void An_exact_reading_still_ranks_above_one_with_slips()
    {
        RunoutCandidate Press(string id, string runout) => new(id, [new RunoutIdentifier(null, runout, "Side A")]);
        var ranking = RunoutMatcher.Rank(
            [new RunoutReading("A", "SVBB-1-11307 G24 -K- MASTERED BY CAPITOL")],
            [Press("slipped", "SVBB-1-11307 G24 -K- MASTERED BY CAPITAL"), Press("exact", "SVBB-1-11307 G24 -K- MASTERED BY CAPITOL")]);
        Assert.Equal(["exact", "slipped"], ranking.Results.Select(r => r.CandidateId));
        Assert.Equal(RunoutMatchLevel.Matches, ranking.Results[0].Level);
        Assert.Equal(RunoutMatchLevel.Close, ranking.Results[1].Level);
    }

    [Fact]
    public void Different_strings_do_not_match()
    {
        Assert.Equal(RunoutMatchLevel.NoMatch, RunoutMatcher.Compare("XYZ-1001-A", "ST-A-791234-A1"));
    }

    private static readonly RunoutCandidate FirstPress = new("uk-1979",
    [
        new(1, "ST-A-791234-A1 STERLING RL", "Side A, etched"),
        new(2, "ST-B-791235-B1 STERLING RL", "Side B, etched"),
    ]);

    private static readonly RunoutCandidate Repress = new("uk-1981",
    [
        new(3, "ST-A-791234-A3 RE1 ▽", "Side A, etched"),
        new(4, "ST-B-791235-B2 RE1 ▽", "Side B, etched"),
    ]);

    private static readonly RunoutCandidate UsPress = new("us-1979",
    [
        new(5, "LNC 4410-A  MASTERDISK", "Side A"),
        new(6, "LNC 4410-B  MASTERDISK", "Side B"),
    ]);

    private static readonly RunoutCandidate NoRunout = new("eu-cd", []);

    [Fact]
    public void Exact_match_ranks_first_and_lists_every_candidate()
    {
        var ranking = RunoutMatcher.Rank([new RunoutReading("A", "ST-A-791234-A3 RE1 ▽")], [FirstPress, Repress, UsPress, NoRunout]);

        Assert.Equal("uk-1981", ranking.Results[0].CandidateId);
        Assert.Equal(RunoutMatchLevel.Matches, ranking.Results[0].Level);
        Assert.Equal("Matches", ranking.Results[0].Label);
        // Never auto-selects: every candidate is still offered, just ranked.
        Assert.Equal(4, ranking.Results.Count);
        Assert.Null(ranking.Advice);
    }

    [Fact]
    public void When_several_pressings_are_close_it_says_so_and_suggests_extra_marks()
    {
        // Griffin types only the stamped part, which both UK pressings start with.
        var ranking = RunoutMatcher.Rank([new RunoutReading("A", "ST-A-791234")], [UsPress, FirstPress, Repress]);

        Assert.Equal(RunoutMatchLevel.Close, ranking.Results[0].Level);
        Assert.Equal(RunoutMatchLevel.Close, ranking.Results[1].Level);
        Assert.Equal(RunoutMatchLevel.NoMatch, ranking.Results[2].Level);
        Assert.Equal("us-1979", ranking.Results[2].CandidateId);
        Assert.Contains("2 pressings are close", ranking.Advice);
        Assert.Contains("extra marks", ranking.Advice);
        Assert.Equal("Close, check the etching", ranking.Results[0].Label);
    }

    [Fact]
    public void Readings_from_both_sides_rank_a_two_side_match_above_a_one_side_match()
    {
        RunoutReading[] readings = [new("A", "ST-A-791234-A1 STERLING RL"), new("B", "ST-B-791235-B1 STERLING RL")];
        var partial = new RunoutCandidate("uk-mixed", [new(7, "ST-A-791234-A1 STERLING RL", "Side A")]);

        var ranking = RunoutMatcher.Rank(readings, [partial, FirstPress]);

        Assert.Equal("uk-1979", ranking.Results[0].CandidateId);
        Assert.Equal(2, ranking.Results[0].MatchingReadings);
        Assert.Equal(1, ranking.Results[1].MatchingReadings);
    }

    [Fact]
    public void Plant_marks_and_initials_typed_with_odd_spacing_still_match()
    {
        var candidate = new RunoutCandidate("plant", [new(8, "PRC-W  SH-1-12345 · JW", "Side A")]);
        var ranking = RunoutMatcher.Rank([new RunoutReading("A", "prcw sh1 12345 jw")], [candidate]);
        Assert.Equal(RunoutMatchLevel.Matches, ranking.Results[0].Level);
    }

    [Fact]
    public void Candidates_with_no_runout_on_file_say_so()
    {
        var ranking = RunoutMatcher.Rank([new RunoutReading("Disc 1", "DIDP 012345")], [NoRunout]);
        Assert.Equal("No runout on file", ranking.Results[0].Label);
        Assert.Contains("Nothing on file matches", ranking.Advice);
    }

    [Fact]
    public void Two_exact_matches_ask_for_more_marks()
    {
        var a = new RunoutCandidate("a", [new(1, "LNC 4410-A", null)]);
        var b = new RunoutCandidate("b", [new(2, "LNC4410A", null)]);
        var ranking = RunoutMatcher.Rank([new RunoutReading("A", "LNC 4410 A")], [a, b]);
        Assert.Contains("2 pressings match", ranking.Advice);
    }

    [Fact]
    public void No_readings_means_no_advice_and_original_order()
    {
        var ranking = RunoutMatcher.Rank([new RunoutReading("A", "  ")], [UsPress, FirstPress]);
        Assert.Null(ranking.Advice);
        Assert.Equal(["us-1979", "uk-1979"], ranking.Results.Select(r => r.CandidateId));
    }

    [Fact]
    public void Among_close_pressings_the_one_overlapping_more_of_the_reading_ranks_first()
    {
        // Endless Summer, SVBB-11307: a photo read "SVBB-1-11307 G24 K MASTERED BY". Many pressings
        // list only the catalog number, which is also close; the Keel pressing's full etching is closer.
        RunoutCandidate Press(string id, string runout) => new(id, [new RunoutIdentifier(null, runout, "Side A")]);
        var bare = Press("au-1974", "SVBB1-11307");
        var keel = Press("ca-1974-keel", "SVBB-1-11307 G24 -K- MASTERED BY CAPITOL");
        var other = Press("ca-1974", "SVBB-1-11307 f6 MASTERED BY CAPITOL");

        var ranking = RunoutMatcher.Rank([new RunoutReading("A", "SVBB-1-11307 G24 K MASTERED BY")], [bare, other, keel]);

        Assert.Equal("ca-1974-keel", ranking.Results[0].CandidateId);
        Assert.Equal(RunoutMatchLevel.Close, ranking.Results[0].Level);
        Assert.Equal(0.98, RunoutMatcher.Overlap("SVBB-1-11307 G24 K MASTERED BY", keel.Runouts[0].Value), 0.01);
        Assert.Equal(0.48, RunoutMatcher.Overlap("SVBB-1-11307 G24 K MASTERED BY", bare.Runouts[0].Value), 0.01);
        // A different plant code is a few slips away: close enough to show, but clearly behind.
        Assert.True(RunoutMatcher.Overlap("SVBB-1-11307 G24 K MASTERED BY", other.Runouts[0].Value) < RunoutMatcher.Overlap("SVBB-1-11307 G24 K MASTERED BY", keel.Runouts[0].Value) - 0.2);
    }

    [Fact]
    public void A_reading_cut_short_still_ranks_the_pressing_that_explains_all_of_it_first()
    {
        // Read live: the model stopped after "G24 K". The bare catalog number covers most of that
        // short reading, but only the Keel pressing's etching accounts for "G24 K".
        RunoutCandidate Press(string id, string runout) => new(id, [new RunoutIdentifier(null, runout, "Side A")]);
        var ranking = RunoutMatcher.Rank(
            [new RunoutReading("A", "SVBB-1-11307 G24 K")],
            [Press("au-1974", "SVBB1-11307"), Press("ca-1974", "SVBB-1-11307 f6 MASTERED BY CAPITOL"), Press("ca-1974-keel", "SVBB-1-11307 G24 -K- MASTERED BY CAPITOL")]);
        Assert.Equal("ca-1974-keel", ranking.Results[0].CandidateId);
        Assert.Equal(0.95, RunoutMatcher.Overlap("SVBB-1-11307 G24 K", "SVBB-1-11307 G24 -K- MASTERED BY CAPITOL"), 0.01);
        Assert.Equal(0.74, RunoutMatcher.Overlap("SVBB-1-11307 G24 K", "SVBB1-11307"), 0.01);
    }

    [Fact]
    public void A_misread_reading_still_ranks_the_right_pressing_first()
    {
        // The 1600 px reading, three slips in all, against the pressings sharing its catalog number.
        RunoutCandidate Press(string id, string runout) => new(id, [new RunoutIdentifier(null, runout, "Side A")]);
        var ranking = RunoutMatcher.Rank(
            [new RunoutReading("A", "SVB-1-11307 G24 -K- MSTERED BY CAPTIONS")],
            [Press("au-1974", "SVBB1-11307"), Press("ca-1974", "SVBB-1-11307 f6 MASTERED BY CAPITOL"), Press("ca-1974-keel", "SVBB-1-11307 G24 -K- MASTERED BY CAPITOL")]);
        Assert.Equal("ca-1974-keel", ranking.Results[0].CandidateId);
        Assert.Equal(RunoutMatchLevel.Close, ranking.Results[0].Level);
    }
}
