using ChapterTool.Avalonia.UI.PlatformPorts;

namespace ChapterTool.Wasm.Services;

public sealed class BrowserFontFamilyCatalog : IFontFamilyCatalog
{
    private BrowserFontCollection? collection;

    public IReadOnlyList<FontFamilyCatalogEntry> Families => collection?.Families ?? [];

    public void SetCollection(BrowserFontCollection value)
    {
        ArgumentNullException.ThrowIfNull(value);
        collection = value;
    }

    public bool TryResolve(string? familyName, out string resolvedFamilyName)
    {
        if (collection is not null)
        {
            return collection.TryResolve(familyName, out resolvedFamilyName);
        }

        resolvedFamilyName = string.Empty;
        return false;
    }
}
