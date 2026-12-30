using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using ChapterTool.Contracts.Configuration;

namespace ChapterTool.Avalonia.UI.PlatformPorts;

public sealed class AvaloniaFontApplicationService(
    IFontFamilyCatalog fontFamilyCatalog,
    string? defaultUiFontFamily = null,
    string defaultMonospaceFontFamily = "monospace",
    Func<string, FontFamily>? fontFamilyResolver = null) : IFontApplicationService
{
    public const string UiFontFamilyKey = "ChapterTool.UiFontFamily";
    public const string MonospaceFontFamilyKey = "ChapterTool.MonospaceFontFamily";
    public const string ShortcutFontFamilyKey = "ChapterTool.ShortcutFontFamily";
    public const string DefaultFontFamilyKey = "Fonts.Default";
    public const string DefaultMonospaceFontFamily = "monospace";

    public FontSettings Resolve(FontSettings settings) => FontSettingsResolver.Resolve(settings, fontFamilyCatalog);

    public void Apply(FontSettings settings)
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

        ApplyTo(application.Resources, settings);
    }

    internal void ApplyTo(IResourceDictionary resources, FontSettings settings)
    {
        var resolved = Resolve(settings);
        var uiFontFamily = !string.IsNullOrWhiteSpace(resolved.UiFontFamily)
            ? resolved.UiFontFamily
            : defaultUiFontFamily;
        var uiFont = string.IsNullOrWhiteSpace(uiFontFamily)
            ? FontFamily.Default
            : ResolveFontFamily(uiFontFamily);
        resources[UiFontFamilyKey] = uiFont;
        if (!string.IsNullOrWhiteSpace(defaultUiFontFamily))
        {
            resources[DefaultFontFamilyKey] = uiFont;
        }

        var monospaceFont = ResolveFontFamily(
            string.IsNullOrEmpty(resolved.MonospaceFontFamily)
                ? defaultMonospaceFontFamily
                : resolved.MonospaceFontFamily);
        resources[MonospaceFontFamilyKey] = monospaceFont;
        if (!string.IsNullOrWhiteSpace(defaultUiFontFamily))
        {
            resources[ShortcutFontFamilyKey] = ResolveFontFamily(defaultMonospaceFontFamily);
        }
    }

    private FontFamily ResolveFontFamily(string familyName) =>
        fontFamilyResolver?.Invoke(familyName) ?? FontFamily.Parse(familyName);
}
