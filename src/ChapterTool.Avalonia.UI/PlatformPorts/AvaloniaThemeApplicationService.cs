using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using ChapterTool.Contracts.Configuration;

namespace ChapterTool.Avalonia.UI.PlatformPorts;

public sealed class AvaloniaThemeApplicationService : IThemeApplicationService
{
    public static IReadOnlyList<string> ImportedThemeColorKeys { get; } =
    [
        "Color.Window", "Color.WindowBorder", "Color.ToolBar", "Color.Popup",
        "Color.PopupBorder", "Color.Contents", "Color.TableHeader", "Color.Border1", "Color.Border2",
        "Color.Hairline", "Color.FlatButton.Background", "Color.PillBackground",
        "Color.Accent", "Color.AccentHover", "Color.AccentPressed", "Color.AccentForeground",
        "Color.FG1", "Color.FG2", "Color.Hover", "Color.Active", "Color.Selection", "Color.Success"
    ];

    public const string FrameNeutralBrushKey = "ChapterTool.FrameNeutralBrush";
    public const string FrameAccurateBrushKey = "ChapterTool.FrameAccurateBrush";
    public const string FrameInexactBrushKey = "ChapterTool.FrameInexactBrush";
    public const string DiagnosticErrorBrushKey = "ChapterTool.DiagnosticErrorBrush";
    public const string LogInformationBrushKey = "ChapterTool.LogInformationBrush";
    public const string LogWarningBrushKey = "ChapterTool.LogWarningBrush";
    public const string LogErrorBrushKey = "ChapterTool.LogErrorBrush";

    public void Apply(ThemeSettings settings)
    {
        var application = Application.Current;
        if (application?.Resources is null)
        {
            return;
        }

        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => Apply(settings));
            return;
        }

        var preset = ThemePresetCatalog.Resolve(settings.PresetId);
        var palette = preset.Palette;
        var resources = application.Resources;
        resources[FrameNeutralBrushKey] = Brush(palette.FrameNeutral);
        resources[FrameAccurateBrushKey] = Brush(palette.FrameAccurate);
        resources[FrameInexactBrushKey] = Brush(palette.FrameInexact);
        resources[DiagnosticErrorBrushKey] = Brush(palette.DiagnosticError);
        resources[LogInformationBrushKey] = Brush(palette.Accent);
        resources[LogWarningBrushKey] = Brush(preset.BaseVariant == ThemeBaseVariant.Dark ? "#FFD580" : "#A15C00");
        resources[LogErrorBrushKey] = Brush(palette.DiagnosticError);

        foreach (var (key, value) in ComputeImportedThemeColors(preset))
        {
            resources[key] = Color.Parse(value);
        }

        application.RequestedThemeVariant = preset.BaseVariant == ThemeBaseVariant.Dark
            ? ThemeVariant.Dark
            : ThemeVariant.Light;
    }

    internal static IReadOnlyDictionary<string, string> ComputeImportedThemeColors(ThemePreset preset)
    {
        var palette = preset.Palette;
        var auxiliary = AuxiliaryPalette(preset, palette);
        var dark = preset.BaseVariant == ThemeBaseVariant.Dark;
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Color.Window"] = auxiliary.Window,
            ["Color.WindowBorder"] = auxiliary.SubtleBorder,
            ["Color.ToolBar"] = auxiliary.Toolbar,
            ["Color.Popup"] = auxiliary.Popup,
            ["Color.PopupBorder"] = auxiliary.SubtleBorder,
            ["Color.Contents"] = auxiliary.Content,
            ["Color.TableHeader"] = auxiliary.Toolbar,
            ["Color.Border1"] = auxiliary.SubtleBorder,
            ["Color.Border2"] = auxiliary.SubtleBorder,
            ["Color.Hairline"] = dark ? "#18FFFFFF" : "#14000000",
            ["Color.FlatButton.Background"] = auxiliary.Control,
            ["Color.PillBackground"] = auxiliary.Pill,
            ["Color.FG1"] = palette.ControlForeground,
            ["Color.FG2"] = palette.MutedForeground,
            ["Color.Hover"] = auxiliary.Hover,
            ["Color.Active"] = dark ? "#22FFFFFF" : palette.ActiveBackground,
            ["Color.Selection"] = auxiliary.Selection,
            ["Color.Accent"] = auxiliary.Accent,
            ["Color.AccentHover"] = Blend(auxiliary.Accent, "#FFFFFF", 0.14),
            ["Color.AccentPressed"] = Blend(auxiliary.Accent, "#000000", 0.14),
            ["Color.AccentForeground"] = palette.AccentForeground,
            ["Color.Success"] = dark ? "#3FB950" : "#1F883D"
        };
    }

    private static SolidColorBrush Brush(string value) => new(Color.Parse(value));

    private static AuxiliaryThemePalette AuxiliaryPalette(ThemePreset preset, ThemePalette palette)
    {
        if (string.Equals(preset.Id, ThemePresetCatalog.DefaultPresetId, StringComparison.Ordinal))
        {
            return new(
                Window: "#EBECF0",
                Toolbar: "#F7F8FA",
                Content: "#FFFFFF",
                Control: "#FFFFFF",
                Pill: "#E3E5EA",
                Popup: "#FFFFFF",
                SubtleBorder: "#DFE1E5",
                Hover: "#0D000000",
                Selection: "#D4E2FF",
                Accent: "#3574F0");
        }

        if (preset.BaseVariant == ThemeBaseVariant.Dark)
        {
            return new(
                Window: palette.WindowBackground,
                Toolbar: Blend(palette.WindowBackground, "#FFFFFF", 0.03),
                Content: Blend(palette.WindowBackground, "#FFFFFF", 0.055),
                Control: Blend(palette.WindowBackground, "#FFFFFF", 0.08),
                Pill: Blend(palette.WindowBackground, "#FFFFFF", 0.08),
                Popup: Blend(palette.WindowBackground, "#FFFFFF", 0.065),
                SubtleBorder: Blend(palette.WindowBackground, "#FFFFFF", 0.13),
                Hover: "#16FFFFFF",
                Selection: palette.ActiveBackground,
                Accent: palette.Accent);
        }

        return new(
            Window: palette.WindowBackground,
            Toolbar: palette.PanelBackground,
            Content: Blend(palette.ControlBackground, "#FFFFFF", 0.5),
            Control: palette.ControlBackground,
            Pill: Blend(palette.WindowBackground, "#000000", 0.05),
            Popup: Blend(palette.ControlBackground, palette.PanelBackground, 0.25),
            SubtleBorder: Blend(palette.Border, palette.WindowBackground, 0.58),
            Hover: "#0D000000",
            Selection: palette.ActiveBackground,
            Accent: palette.Accent);
    }

    private static string Blend(string first, string second, double amount)
    {
        var a = Color.Parse(first);
        var b = Color.Parse(second);
        var ratio = Math.Clamp(amount, 0, 1);
        return Color.FromArgb(
            Channel(a.A, b.A),
            Channel(a.R, b.R),
            Channel(a.G, b.G),
            Channel(a.B, b.B)).ToString();
        byte Channel(byte left, byte right) => (byte)Math.Round(left + (right - left) * ratio);
    }

    private sealed record AuxiliaryThemePalette(
        string Window,
        string Toolbar,
        string Content,
        string Control,
        string Pill,
        string Popup,
        string SubtleBorder,
        string Hover,
        string Selection,
        string Accent);
}
