using System.Diagnostics;
using System.Globalization;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using ChapterTool.Avalonia.UI.PlatformPorts;

namespace ChapterTool.Wasm.Services;

public sealed record BrowserFontLoadMetrics(
    double ByteLoadMilliseconds,
    double TypefaceDecodeMilliseconds,
    int ByteCount,
    int FaceCount);

public sealed class BrowserFontCollection : FontCollectionBase, IFontFamilyCatalog
{
    public const string LatinUiFamily = "Noto Sans";
    public const string MonospaceFamily = "Iosevka";
    public const string SimplifiedChineseFamily = "Noto Sans CJK SC";
    public const string JapaneseFamily = "Noto Sans CJK JP";

    private static readonly Uri CollectionKey = new("fonts:chaptertool.browser", UriKind.Absolute);
    private static readonly IReadOnlyDictionary<string, string> ExpectedFamilies =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["latin-ui"] = LatinUiFamily,
            ["monospace-ui-editor"] = MonospaceFamily,
            ["content-fallback-zh-CN"] = SimplifiedChineseFamily,
            ["content-fallback-ja-JP"] = JapaneseFamily,
        };

    private readonly Dictionary<string, string> canonicalNames;
    private int registered;

    private BrowserFontCollection(IReadOnlyList<BrowserFontDescriptor> faces)
    {
        Faces = faces;
        LoadMetrics = new BrowserFontLoadMetrics(0, 0, 0, faces.Count);
        canonicalNames = faces.ToDictionary(
            static face => face.Family,
            static face => face.Family,
            StringComparer.OrdinalIgnoreCase);
        Families = faces
            .Select(static face => new FontFamilyCatalogEntry(face.Family))
            .OrderBy(static family => family.FamilyName, StringComparer.Ordinal)
            .ToArray();
    }

    public override Uri Key => CollectionKey;

    public static FontFamily FontFamilyFor(string familyName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(familyName);
        return new FontFamily($"{CollectionKey}#{familyName}");
    }

    public IReadOnlyList<BrowserFontDescriptor> Faces { get; }

    public IReadOnlyList<FontFamilyCatalogEntry> Families { get; }

    public int RegisteredFaceCount => Faces.Count;

    public BrowserFontLoadMetrics LoadMetrics { get; private set; }

    public bool TryResolve(string? familyName, out string resolvedFamilyName)
    {
        if (!string.IsNullOrWhiteSpace(familyName)
            && canonicalNames.TryGetValue(familyName.Trim(), out var canonicalName))
        {
            resolvedFamilyName = canonicalName;
            return true;
        }

        resolvedFamilyName = string.Empty;
        return false;
    }

    public static async ValueTask<BrowserFontCollection> LoadAsync(
        IReadOnlyList<BrowserFontDescriptor> descriptors,
        Func<string, CancellationToken, ValueTask<byte[]>> readFontAsync,
        Func<byte[], Stream>? createStream = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(descriptors);
        ArgumentNullException.ThrowIfNull(readFontAsync);
        if (descriptors.Count != ExpectedFamilies.Count)
        {
            throw new InvalidDataException("The release font manifest does not contain four browser faces.");
        }

        var byRole = new Dictionary<string, BrowserFontDescriptor>(StringComparer.Ordinal);
        foreach (var descriptor in descriptors)
        {
            if (!ExpectedFamilies.TryGetValue(descriptor.Role, out var expectedFamily)
                || !string.Equals(descriptor.Family, expectedFamily, StringComparison.Ordinal)
                || !string.Equals(descriptor.Style, "Regular", StringComparison.Ordinal)
                || descriptor.Weight != 400
                || !string.Equals(descriptor.Format, Path.GetExtension(descriptor.Url).TrimStart('.'), StringComparison.OrdinalIgnoreCase)
                || !Uri.TryCreate(descriptor.Url, UriKind.Relative, out _)
                || !byRole.TryAdd(descriptor.Role, descriptor))
            {
                throw new InvalidDataException("The release font manifest contains an invalid browser face.");
            }
        }

        if (byRole.Count != ExpectedFamilies.Count)
        {
            throw new InvalidDataException("The release font manifest has an incomplete browser face set.");
        }

        var orderedFaces = ExpectedFamilies
            .Select(entry => byRole[entry.Key])
            .ToArray();
        var collection = new BrowserFontCollection(orderedFaces);
        var byteLoadMilliseconds = 0d;
        var typefaceDecodeMilliseconds = 0d;
        var byteCount = 0;
        var streamFactory = createStream ?? (static bytes => new MemoryStream(bytes, writable: false));
        var registeredUrls = new HashSet<string>(StringComparer.Ordinal);

        foreach (var descriptor in orderedFaces)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!registeredUrls.Add(descriptor.Url))
            {
                throw new InvalidDataException("Each browser font face must have a unique content URL.");
            }

            var byteLoadStart = Stopwatch.GetTimestamp();
            var bytes = await readFontAsync(descriptor.Url, cancellationToken);
            byteLoadMilliseconds += Stopwatch.GetElapsedTime(byteLoadStart).TotalMilliseconds;
            byteCount = checked(byteCount + bytes.Length);

            await using var stream = streamFactory(bytes);
            if (!stream.CanRead || !stream.CanSeek)
            {
                throw new InvalidDataException("A browser font stream must be readable and seekable.");
            }

            stream.Position = 0;
            var decodeStart = Stopwatch.GetTimestamp();
            if (!collection.TryAddGlyphTypeface(stream, out var glyphTypeface)
                || glyphTypeface is null
                || !string.Equals(glyphTypeface.FamilyName, descriptor.Family, StringComparison.Ordinal)
                || glyphTypeface.Style != FontStyle.Normal
                || (int)glyphTypeface.Weight != descriptor.Weight)
            {
                throw new InvalidDataException($"The downloaded face does not match its manifest metadata: {descriptor.Family}.");
            }

            typefaceDecodeMilliseconds += Stopwatch.GetElapsedTime(decodeStart).TotalMilliseconds;
        }

        collection.LoadMetrics = new BrowserFontLoadMetrics(
            byteLoadMilliseconds,
            typefaceDecodeMilliseconds,
            byteCount,
            orderedFaces.Length);
        return collection;
    }

    public TimeSpan RegisterWith(FontManager fontManager)
    {
        ArgumentNullException.ThrowIfNull(fontManager);
        if (Interlocked.CompareExchange(ref registered, 1, 0) != 0)
        {
            return TimeSpan.Zero;
        }

        var start = Stopwatch.GetTimestamp();
        try
        {
            fontManager.AddFontCollection(this);
            return Stopwatch.GetElapsedTime(start);
        }
        catch
        {
            Volatile.Write(ref registered, 0);
            throw;
        }
    }

    public static void ConfigureFontManagerOptions(FontManagerOptions options, string? cultureName)
    {
        ArgumentNullException.ThrowIfNull(options);

        var cjkFallbacks = string.Equals(cultureName, "zh-CN", StringComparison.OrdinalIgnoreCase)
            ? new[] { SimplifiedChineseFamily, JapaneseFamily }
            : string.Equals(cultureName, "ja-JP", StringComparison.OrdinalIgnoreCase)
                ? new[] { JapaneseFamily, SimplifiedChineseFamily }
                : new[] { SimplifiedChineseFamily, JapaneseFamily };

        options.DefaultFamilyName = FontFamilyFor(LatinUiFamily).ToString();
        options.FontFallbacks =
        [
            .. cjkFallbacks.Select(static family => new FontFallback { FontFamily = FontFamilyFor(family) }),
        ];
        options.FontFamilyMappings = new Dictionary<string, FontFamily>(StringComparer.OrdinalIgnoreCase)
        {
            ["sans-serif"] = FontFamilyFor(LatinUiFamily),
            ["monospace"] = FontFamilyFor(MonospaceFamily),
            ["ui-monospace"] = FontFamilyFor(MonospaceFamily),
        };
    }
}
