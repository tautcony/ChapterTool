using System.Runtime.Versioning;
using ChapterTool.Wasm.Services;

namespace ChapterTool.Wasm.Tests;

[SupportedOSPlatform("browser")]
public sealed class BrowserFontManifestAdapterTests
{
    [Fact]
    public async Task ReadAsyncReturnsReleaseManifestDescriptorsThroughTypedInterop()
    {
        const string descriptorJson = """
            [
              {"role":"latin-ui","family":"Noto Sans","style":"Regular","weight":400,"format":"ttf","url":"fonts/noto.aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.ttf"},
              {"role":"monospace-ui-editor","family":"Iosevka","style":"Regular","weight":400,"format":"ttf","url":"fonts/io.aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.ttf"},
              {"role":"content-fallback-zh-CN","family":"Noto Sans CJK SC","style":"Regular","weight":400,"format":"otf","url":"fonts/sc.aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.otf"},
              {"role":"content-fallback-ja-JP","family":"Noto Sans CJK JP","style":"Regular","weight":400,"format":"otf","url":"fonts/jp.aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.otf"}
            ]
            """;
        var interop = new FakeBrowserInterop { FontDescriptorsJson = descriptorJson };
        var adapter = new BrowserFontManifestAdapter(interop);

        var descriptors = await adapter.ReadAsync();

        Assert.Equal(4, descriptors.Count);
        Assert.Equal("Noto Sans CJK SC", descriptors[2].Family);
        Assert.Equal("otf", descriptors[2].Format);
        Assert.Equal(["getReleaseFontDescriptors"], interop.Calls);
    }

    [Fact]
    public async Task FontByteAdapterResolvesReleaseManifestAndReturnsCachedFontBytes()
    {
        var expected = new byte[] { 0x4F, 0x54, 0x54, 0x4F };
        var interop = new FakeBrowserInterop { FileBytes = expected };

        var actual = await new BrowserFontByteAdapter(interop).ReadAsync("fonts/font.abc.otf");

        Assert.Equal(expected, actual);
        Assert.Equal("fonts/manifest.json", interop.LastFontManifestUrl);
        Assert.Equal("fonts/font.abc.otf", interop.LastFontUrl);
        Assert.Equal(["getReleaseManifestUrl", "getFontBytes"], interop.Calls);
    }
}
