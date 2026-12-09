using MudBlazor;

namespace LifeHub.Web.Theme;

/// <summary>
/// MudBlazor theme built from tokens.css. The hex values here mirror the semantic tokens;
/// wwwroot/css/mud-overrides.css then re-points MudBlazor's CSS variables at the tokens
/// themselves so module accents ([data-module]) flow through MudBlazor components too.
/// </summary>
public static class LifeHubTheme
{
    private static readonly string[] FontStack = ["Atkinson Hyperlegible Next", "ui-sans-serif", "system-ui", "-apple-system", "Segoe UI", "Roboto", "sans-serif"];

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
            Background = "#0F1217",
            BackgroundGray = "#161A21",
            Surface = "#1D222B",
            AppbarBackground = "#0B0E13",
            AppbarText = "#F1F5FA",
            DrawerBackground = "#0B0E13",
            DrawerText = "#F1F5FA",
            DrawerIcon = "#9AA6B8",
            TextPrimary = "#F1F5FA",
            TextSecondary = "#9AA6B8",
            TextDisabled = "#8B95A7",
            ActionDefault = "#9AA6B8",
            ActionDisabled = "#8B95A7",
            ActionDisabledBackground = "#2A303B",
            Divider = "#2A303B",
            DividerLight = "#2A303B",
            LinesDefault = "#6B7585",
            LinesInputs = "#6B7585",
            TableLines = "#2A303B",
            OverlayDark = "rgba(5,7,10,0.72)",
        },
        Typography = new Typography
        {
            Default = new DefaultTypography { FontFamily = FontStack, FontSize = "1rem", LineHeight = "1.5", LetterSpacing = "normal" },
            H1 = new H1Typography { FontFamily = FontStack, FontSize = "1.75rem", FontWeight = "650", LetterSpacing = "-0.01em" },
            H2 = new H2Typography { FontFamily = FontStack, FontSize = "1.375rem", FontWeight = "650", LetterSpacing = "-0.01em" },
            H3 = new H3Typography { FontFamily = FontStack, FontSize = "1.125rem", FontWeight = "650" },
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
