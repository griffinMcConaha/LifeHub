using System.Globalization;
using System.Text.RegularExpressions;

namespace LifeHub.Tests.Web;

/// <summary>
/// Guards the accessibility contract in tokens.css: text 4.5:1 on every surface,
/// interactive borders and focus rings 3:1, dark text on accent fills.
/// </summary>
public partial class TokenContrastTests
{
    private static readonly Dictionary<string, string> Primitives = LoadPrimitives();

    // Dark theme (decision 079): black base, card, raised (sheets, dialogs), sidebar, media base, media raised.
    private static readonly string[] Surfaces = ["#000000", "#1C1C1E", "#2C2C2E", "#0E0E10", "#08070C", "#17151C"];

    [Theory]
    [InlineData("#FFFFFF")] // text-primary
    [InlineData("#AEAEB2")] // text-muted
    [InlineData("#98989F")] // text-subtle
    [InlineData("#75A9FF")] // text-link
    [InlineData("#3FD18B")] // green
    [InlineData("#F26D6D")] // red
    [InlineData("#F2B45C")] // amber
    [InlineData("#A68BFF")] // purple accent text
    [InlineData("#3FBF8F")] // teal accent text
    public void Text_colours_reach_4_5_to_1_on_every_surface(string text)
    {
        Assert.Contains(text, Primitives.Values, StringComparer.OrdinalIgnoreCase);
        foreach (var surface in Surfaces)
        {
            Assert.True(Contrast(text, surface) >= 4.5, $"{text} on {surface} is {Contrast(text, surface):0.00}:1");
        }
    }

    [Theory]
    [InlineData("#7C7C84")] // border-interactive
    [InlineData("#75A9FF")] // focus ring
    [InlineData("#A68BFF")] // media focus ring
    public void Interactive_borders_and_focus_rings_reach_3_to_1(string colour)
    {
        foreach (var surface in Surfaces)
        {
            Assert.True(Contrast(colour, surface) >= 3, $"{colour} on {surface} is {Contrast(colour, surface):0.00}:1");
        }
    }

    [Theory]
    [InlineData("#4388F5")]
    [InlineData("#A68BFF")]
    [InlineData("#3FBF8F")]
    [InlineData("#75A9FF")]
    public void Accent_fills_carry_dark_text(string accent)
    {
        Assert.True(Contrast("#0F1217", accent) >= 4.5);
        Assert.True(Contrast("#FFFFFF", "#4388F5") < 4.5, "white on blue-500 is the documented failure");
    }

    // Light theme ([data-theme="light"]): base, card/raised, sidebar, media base, media raised, shell active row.
    private static readonly string[] LightSurfaces = ["#F2F2F7", "#FFFFFF", "#E9E9EE", "#F2F1F7", "#FAF9FD", "#DCE2EA"];

    [Theory]
    [InlineData("#12151B")] // text-primary
    [InlineData("#465163")] // text-muted
    [InlineData("#566174")] // text-subtle
    [InlineData("#1D5BC4")] // text-link, blue accent text, focus ring
    [InlineData("#0E7040")] // green
    [InlineData("#B02E2E")] // red
    [InlineData("#7D5000")] // amber
    [InlineData("#6545CF")] // purple accent text
    [InlineData("#0B6A4A")] // teal accent text
    [InlineData("#2C2C2E")] // shell accent (text in the palette and snackbars)
    public void Light_text_colours_reach_4_5_to_1_on_every_light_surface(string text)
    {
        Assert.Contains(text, Primitives.Values, StringComparer.OrdinalIgnoreCase);
        foreach (var surface in LightSurfaces)
        {
            Assert.True(Contrast(text, surface) >= 4.5, $"{text} on {surface} is {Contrast(text, surface):0.00}:1");
        }
    }

    [Theory]
    [InlineData("#717A87")] // border-interactive
    [InlineData("#1D5BC4")] // focus ring
    [InlineData("#6545CF")] // media focus ring
    public void Light_interactive_borders_and_focus_rings_reach_3_to_1(string colour)
    {
        foreach (var surface in LightSurfaces)
        {
            Assert.True(Contrast(colour, surface) >= 3, $"{colour} on {surface} is {Contrast(colour, surface):0.00}:1");
        }
    }

    [Fact]
    public void Light_fills_keep_their_text_readable()
    {
        Assert.True(Contrast("#0F1217", "#F2B45C") >= 4.5, "dark text on the amber banner and notification dot");
        Assert.True(Contrast("#FFFFFF", "#2C2C2E") >= 4.5, "white on the shell accent (the tab bar's add button)");
    }

    [Fact]
    public void Apple_style_controls_stay_readable()
    {
        Assert.True(Contrast("#FFFFFF", "#D70015") >= 4.5, "white count on the red badge");
        Assert.True(Contrast("#FFFFFF", "#636366") >= 4.5, "white text on the selected segment (dark theme)");
        Assert.True(Contrast("#30D158", "#1C1C1E") >= 3, "a switch that's on, against a dark card");
        Assert.True(Contrast("#248A3D", "#FFFFFF") >= 3, "a switch that's on, against a light card");
        Assert.True(Contrast("#7C7C84", "#1C1C1E") >= 3, "a switch that's off keeps a 3:1 outline (dark)");
        Assert.True(Contrast("#717A87", "#FFFFFF") >= 3, "a switch that's off keeps a 3:1 outline (light)");
    }

    [Fact]
    public void Problem_strips_keep_their_heading_readable()
    {
        Assert.True(Contrast("#0F1217", "#F26D6D") >= 4.5, "dark text on the red strip (dark theme)");
        Assert.True(Contrast("#FFFFFF", "#B02E2E") >= 4.5, "white text on the red strip (light theme)");
    }

    [Fact]
    public void Dark_tab_bar_add_button_and_selected_tab_are_readable()
    {
        Assert.True(Contrast("#FFFFFF", "#4388F5") >= 3, "white plus on the blue glass Quick add button (an icon, so 3:1)");
        Assert.True(Contrast("#FFFFFF", "#1D5BC4") >= 4.5, "white plus on the light theme's blue glass");
        Assert.True(Contrast("#000000", "#D1D1D6") >= 4.5, "black on the shell accent (the tab bar's add button)");
        Assert.True(Contrast("#75A9FF", "#2C2C2E") >= 3, "the selected tab's icon on the frosted bar");
    }

    // Decision 090: the coloured glow at the top of every page. Page text starts no higher than where the glow
    // is at about 35% of its peak (the peak sits above the screen; see glass.css), so the subtle text colour
    // must still reach 4.5:1 there, for every module's colour, over both glows at once.
    [Theory]
    [InlineData("--blue-500")]
    [InlineData("--teal-500")]
    [InlineData("--purple-400")]
    public void Page_glow_keeps_subtle_text_readable(string accent)
    {
        var css = ReadTokens();
        var glows = PageGlow().Matches(css);
        var pinks = PageGlow2().Matches(css);
        Assert.True(glows.Count >= 2 && pinks.Count >= 2, "a dark and a light --page-glow and --page-glow-2");
        const double whereTextStarts = 0.35;
        string Behind(string surface, int glowIndex)
        {
            var a = double.Parse(glows[glowIndex].Groups[1].Value, CultureInfo.InvariantCulture) / 100 * whereTextStarts;
            var p = double.Parse(pinks[glowIndex].Groups[1].Value, CultureInfo.InvariantCulture) / 100 * whereTextStarts;
            return Mix(Primitives[accent], a, Mix(Primitives["--pink-glow"], p, surface));
        }
        Assert.True(Contrast(Primitives["--gray-400"], Behind("#000000", 0)) >= 4.5, $"dark subtle text on the {accent} glow");
        Assert.True(Contrast(Primitives["--graphite-600"], Behind(Primitives["--paper-50"], 1)) >= 4.5, $"light subtle text on the {accent} glow");
        Assert.True(Contrast(Primitives["--graphite-600"], Behind(Primitives["--paper-75"], 1)) >= 4.5, $"light subtle text on the {accent} glow (MediaVault's paper)");
    }

    // Decision 094: each phone tab's own colour, on its icon and label, sits on the selected tab's lens: the
    // bar (taken as its darkest likely look, iOS's gray 6 or white) under a lens of --tab-lens tinted 10% with
    // the same colour. The label is small text, so 4.5:1.
    [Theory]
    [InlineData("#FF9BBE")] // Home
    [InlineData("#5FD3A6")] // LifeOS
    [InlineData("#C4B0FF")] // MediaVault
    [InlineData("#8AB8FF")] // Finance
    public void Dark_tab_colours_are_readable_on_their_lens(string colour)
    {
        var lens = Mix("#FFFFFF", 0.10, "#1C1C1E");
        Assert.True(Contrast(colour, Mix(colour, 0.10, lens)) >= 4.5, $"{colour} on its tinted lens");
    }

    [Theory]
    [InlineData("--pink-700")]
    [InlineData("--teal-700")]
    [InlineData("--purple-700")]
    [InlineData("--blue-700")]
    public void Light_tab_colours_are_readable_on_their_lens(string token)
    {
        var colour = Primitives[token];
        var lens = Mix("#787880", 0.10, "#FFFFFF");
        Assert.True(Contrast(colour, Mix(colour, 0.10, lens)) >= 4.5, $"{token} on its tinted lens");
    }

    private static string Mix(string top, double amount, string bottom)
    {
        int C(string hex, int i) => int.Parse(hex.AsSpan(1 + i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var parts = Enumerable.Range(0, 3).Select(i => (int)Math.Round(C(top, i * 2) * amount + C(bottom, i * 2) * (1 - amount)));
        return "#" + string.Concat(parts.Select(v => v.ToString("X2", CultureInfo.InvariantCulture)));
    }

    private static string ReadTokens()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "LifeHub.sln"))) dir = Path.GetDirectoryName(dir);
        return File.ReadAllText(Path.Combine(dir!, "src", "LifeHub.Web", "wwwroot", "tokens.css"));
    }

    [GeneratedRegex(@"--page-glow:\s*color-mix\(in srgb, var\(--accent\) (\d+)%")]
    private static partial Regex PageGlow();

    [GeneratedRegex(@"--page-glow-2:\s*color-mix\(in srgb, var\(--pink-glow\) (\d+)%")]
    private static partial Regex PageGlow2();

    private static Dictionary<string, string> LoadPrimitives()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "LifeHub.sln"))) dir = Path.GetDirectoryName(dir);
        var css = File.ReadAllText(Path.Combine(dir!, "src", "LifeHub.Web", "wwwroot", "tokens.css"));
        return HexDeclaration().Matches(css)
            .GroupBy(m => m.Groups[1].Value)
            .ToDictionary(g => g.Key, g => g.First().Groups[2].Value);
    }

    private static double Contrast(string a, string b)
    {
        var la = Luminance(a);
        var lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(string hex)
    {
        hex = hex.TrimStart('#');
        double Channel(int i)
        {
            var c = int.Parse(hex.AsSpan(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(0) + 0.7152 * Channel(2) + 0.0722 * Channel(4);
    }

    [GeneratedRegex(@"(--[a-z0-9-]+):\s*(#[0-9A-Fa-f]{6})")]
    private static partial Regex HexDeclaration();
}
