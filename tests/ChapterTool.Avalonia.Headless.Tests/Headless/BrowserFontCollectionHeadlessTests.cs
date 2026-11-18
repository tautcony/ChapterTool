using System.Globalization;
using System.Runtime.Versioning;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using ChapterTool.Avalonia.Headless.Tests.Headless;
using ChapterTool.Wasm.Services;

namespace ChapterTool.Avalonia.Headless.Tests.Headless;

[Collection(AvaloniaHeadlessTestCollection.Name)]
[SupportedOSPlatform("browser")]
public sealed class BrowserFontCollectionHeadlessTests
{
    [AvaloniaFact]
    public async Task RegistersTrueTypeAndOpenTypeFacesOnceAndUsesCjkFallbacks()
    {
        var descriptors = Descriptors();
        var bytesByUrl = descriptors.ToDictionary(
            static face => face.Url,
            face => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "BrowserFonts", ApprovedFileName(face.Role))));
        var readCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        var streams = new List<TrackingMemoryStream>();

        var collection = await BrowserFontCollection.LoadAsync(
            descriptors,
            (url, _) =>
            {
                readCounts[url] = readCounts.GetValueOrDefault(url) + 1;
                return ValueTask.FromResult(bytesByUrl[url]);
            },
            bytes =>
            {
                var stream = new TrackingMemoryStream(bytes);
                streams.Add(stream);
                return stream;
            });

        try
        {
            var registrationDuration = collection.RegisterWith(FontManager.Current);
            var metrics = collection.LoadMetrics;
            Assert.Equal(bytesByUrl.Values.Sum(static bytes => bytes.Length), metrics.ByteCount);
            Assert.Equal(4, metrics.FaceCount);
            Assert.True(metrics.ByteLoadMilliseconds >= 0);
            Assert.True(metrics.TypefaceDecodeMilliseconds >= 0);
            Assert.True(registrationDuration >= TimeSpan.Zero);
            Assert.True(FontManager.Current.TryGetGlyphTypeface(
                new Typeface(BrowserFontCollection.FontFamilyFor(BrowserFontCollection.LatinUiFamily)),
                out var registeredUiTypeface));
            Assert.Equal(BrowserFontCollection.LatinUiFamily, registeredUiTypeface.FamilyName);

            Assert.Equal(4, collection.RegisteredFaceCount);
            Assert.Equal(4, collection.Families.Count);
            Assert.True(collection.TryGetGlyphTypeface(
                BrowserFontCollection.LatinUiFamily,
                FontStyle.Normal,
                FontWeight.Normal,
                FontStretch.Normal,
                out _));
            Assert.True(collection.TryGetGlyphTypeface(
                BrowserFontCollection.MonospaceFamily,
                FontStyle.Normal,
                FontWeight.Normal,
                FontStretch.Normal,
                out _));
            Assert.True(collection.TryGetGlyphTypeface(
                BrowserFontCollection.SimplifiedChineseFamily,
                FontStyle.Normal,
                FontWeight.Normal,
                FontStretch.Normal,
                out _));
            Assert.True(collection.TryGetGlyphTypeface(
                BrowserFontCollection.JapaneseFamily,
                FontStyle.Normal,
                FontWeight.Normal,
                FontStretch.Normal,
                out _));

            Assert.True(collection.TryMatchCharacter(
                0x7B2C,
                FontStyle.Normal,
                FontWeight.Normal,
                FontStretch.Normal,
                BrowserFontCollection.LatinUiFamily,
                CultureInfo.GetCultureInfo("zh-CN"),
                out var chineseFallback));
            Assert.Contains(BrowserFontCollection.SimplifiedChineseFamily, chineseFallback.FontFamily.Name);
            Assert.True(collection.TryMatchCharacter(
                0x76F4,
                FontStyle.Normal,
                FontWeight.Normal,
                FontStretch.Normal,
                BrowserFontCollection.LatinUiFamily,
                CultureInfo.GetCultureInfo("ja-JP"),
                out var japaneseFallback));
            Assert.Contains(BrowserFontCollection.JapaneseFamily, japaneseFallback.FontFamily.Name);

            var catalog = Assert.IsAssignableFrom<ChapterTool.Avalonia.UI.PlatformPorts.IFontFamilyCatalog>(collection);
            Assert.True(catalog.TryResolve("  iOsEvKa ", out var resolvedFamily));
            Assert.Equal(BrowserFontCollection.MonospaceFamily, resolvedFamily);
            Assert.False(catalog.TryResolve("Unsupported Desktop Family", out _));

            Assert.Equal(4, collection.Families.Count);
            Assert.All(streams, static stream => Assert.True(stream.WasDisposed));
            Assert.All(readCounts.Values, static count => Assert.Equal(1, count));

            var fontOptions = new FontManagerOptions();
            BrowserFontCollection.ConfigureFontManagerOptions(fontOptions, "ja-JP");
            var keyedUiFamily = BrowserFontCollection.FontFamilyFor(BrowserFontCollection.LatinUiFamily);
            Assert.Equal("fonts:chaptertool.browser#Noto Sans", keyedUiFamily.ToString());
            Assert.Equal("fonts:chaptertool.browser", keyedUiFamily.Key?.ToString());
            Assert.Equal(keyedUiFamily.ToString(), fontOptions.DefaultFamilyName);
            Assert.Equal(BrowserFontCollection.LatinUiFamily, fontOptions.FontFamilyMappings!["sans-serif"].Name);
            Assert.Equal(BrowserFontCollection.MonospaceFamily, fontOptions.FontFamilyMappings["monospace"].Name);
            Assert.Equal("fonts:chaptertool.browser", fontOptions.FontFamilyMappings["sans-serif"].Key?.ToString());
            Assert.Equal("fonts:chaptertool.browser", fontOptions.FontFamilyMappings["monospace"].Key?.ToString());
            Assert.Equal(
                new[] { BrowserFontCollection.JapaneseFamily, BrowserFontCollection.SimplifiedChineseFamily },
                fontOptions.FontFallbacks!.Select(static fallback => fallback.FontFamily.Name));
            Assert.All(fontOptions.FontFallbacks!, fallback =>
                Assert.Equal("fonts:chaptertool.browser", fallback.FontFamily.Key?.ToString()));
        }
        finally
        {
            FontManager.Current.RemoveFontCollection(collection.Key);
        }
    }

    private static BrowserFontDescriptor[] Descriptors() =>
    [
        Descriptor("latin-ui", BrowserFontCollection.LatinUiFamily, "ttf", "NotoSans-Regular.ttf"),
        Descriptor("monospace-ui-editor", BrowserFontCollection.MonospaceFamily, "ttf", "Iosevka-Regular.ttf"),
        Descriptor("content-fallback-zh-CN", BrowserFontCollection.SimplifiedChineseFamily, "otf", "NotoSansCJKsc-Regular.otf"),
        Descriptor("content-fallback-ja-JP", BrowserFontCollection.JapaneseFamily, "otf", "NotoSansCJKjp-Regular.otf"),
    ];

    private static BrowserFontDescriptor Descriptor(string role, string family, string format, string file) =>
        new(role, family, "Regular", 400, format, $"fonts/{Path.GetFileNameWithoutExtension(file)}.{new string('a', 64)}.{format}");

    private static string ApprovedFileName(string role) => role switch
    {
        "latin-ui" => "NotoSans-Regular.ttf",
        "monospace-ui-editor" => "Iosevka-Regular.ttf",
        "content-fallback-zh-CN" => "NotoSansCJKsc-Regular.otf",
        "content-fallback-ja-JP" => "NotoSansCJKjp-Regular.otf",
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "The test font role has no approved asset.")
    };

    private sealed class TrackingMemoryStream(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        public bool WasDisposed { get; private set; }

        public override ValueTask DisposeAsync()
        {
            WasDisposed = true;
            return base.DisposeAsync();
        }
    }
}
