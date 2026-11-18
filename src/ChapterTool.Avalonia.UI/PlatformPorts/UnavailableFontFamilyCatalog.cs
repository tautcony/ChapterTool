namespace ChapterTool.Avalonia.UI.PlatformPorts;

/// <summary>Provides no host font enumeration when the runtime cannot enumerate system fonts.</summary>
public sealed class UnavailableFontFamilyCatalog : IFontFamilyCatalog
{
    public IReadOnlyList<FontFamilyCatalogEntry> Families => [];

    public bool TryResolve(string? familyName, out string resolvedFamilyName)
    {
        resolvedFamilyName = string.Empty;
        return false;
    }
}
