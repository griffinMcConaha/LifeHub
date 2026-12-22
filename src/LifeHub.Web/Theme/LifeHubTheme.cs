using MudBlazor;

namespace LifeHub.Web.Theme;

/// <summary>
/// MudBlazor theme built from tokens.css. The hex values here mirror the semantic tokens;
/// wwwroot/css/mud-overrides.css then re-points MudBlazor's CSS variables at the tokens
/// themselves so module accents ([data-module]) flow through MudBlazor components too.
/// </summary>
public static class LifeHubTheme
{
    private static readonly string[] FontStack = ["-apple-system", "BlinkMacSystemFont", "system-ui", "Segoe UI", "Roboto", "Atkinson Hyperlegible Next", "sans-serif"];

    public static MudTheme Theme { get; } = new()
    {
        PaletteDark = new PaletteDark
        {
            Primary = "#4388F5",
            PrimaryContrastText = "#0F1217",
            Secondary = "#A68BFF",
            SecondaryContrastText = "#0F1217",
            Tertiary = "#3FBF8F",
            Success = "#3FD18B",
            SuccessContrastText = "#0F1217",
            Error = "#F26D6D",
            ErrorContrastText = "#0F1217",
            Warning = "#F2B45C",
            WarningContrastText = "#0F1217",
            Info = "#75A9FF",
            InfoContrastText = "#0F1217",
            Background = "#000000",
            BackgroundGray = "#2C2C2E",
            Surface = "#1C1C1E",
            AppbarBackground = "#000000",
            AppbarText = "#FFFFFF",
            DrawerBackground = "#0E0E10",
            DrawerText = "#FFFFFF",
            DrawerIcon = "#AEAEB2",
            TextPrimary = "#FFFFFF",
            TextSecondary = "#AEAEB2",
            TextDisabled = "#98989F",
            ActionDefault = "#AEAEB2",
            ActionDisabled = "#98989F",
            ActionDisabledBackground = "#38383A",
            Divider = "#38383A",
            DividerLight = "#38383A",
            LinesDefault = "#7C7C84",
            LinesInputs = "#7C7C84",
            TableLines = "#38383A",
            OverlayDark = "rgba(0,0,0,0.72)",
        },
        Typography = new Typography
        {
            Default = new DefaultTypography { FontFamily = FontStack, FontSize = "1rem", LineHeight = "1.5", LetterSpacing = "normal" },
            H1 = new H1Typography { FontFamily = FontStack, FontSize = "2.125rem", FontWeight = "700", LetterSpacing = "-0.01em" },
            H2 = new H2Typography { FontFamily = FontStack, FontSize = "1.375rem", FontWeight = "700", LetterSpacing = "-0.015em" },
            H3 = new H3Typography { FontFamily = FontStack, FontSize = "1.125rem", FontWeight = "700" },
            Button = new ButtonTypography { FontFamily = FontStack, FontWeight = "600", TextTransform = "none", LetterSpacing = "normal" },
            Body1 = new Body1Typography { FontFamily = FontStack },
            Body2 = new Body2Typography { FontFamily = FontStack },
            Caption = new CaptionTypography { FontFamily = FontStack },
            Subtitle1 = new Subtitle1Typography { FontFamily = FontStack },
            Subtitle2 = new Subtitle2Typography { FontFamily = FontStack },
            Overline = new OverlineTypography { FontFamily = FontStack },
        },
        LayoutProperties = new LayoutProperties
        {
            DefaultBorderRadius = "12px",
            AppbarHeight = "60px",
            DrawerWidthLeft = "248px",
        },
        // Lighter surfaces show elevation; no heavy Material shadows.
        Shadows = new Shadow { Elevation = [.. Enumerable.Repeat("none", 26)] },
    };
}
