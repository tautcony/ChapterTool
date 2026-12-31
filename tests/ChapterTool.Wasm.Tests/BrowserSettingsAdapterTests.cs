using System.Runtime.Versioning;
using System.Text.Json;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Contracts.Configuration;
using ChapterTool.Contracts.PlatformPorts;
using ChapterTool.Contracts.Shortcuts;
using ChapterTool.Wasm.Services;

namespace ChapterTool.Wasm.Tests;

[SupportedOSPlatform("browser")]
public sealed class BrowserSettingsAdapterTests
{
    [Fact]
    public async Task LoadUsesTheCurrentKeyAndSchemaAndDoesNotRewriteExistingDocuments()
    {
        var legacySettings = """{"schemaVersion":1,"application":{"language":"zh-CN","defaultSaveFormat":"Xml"}}""";
        var interop = new FakeBrowserInterop { SettingsJson = legacySettings };
        await using var store = new BrowserSettingsStore(interop);

        var loaded = await store.LoadAsync(CancellationToken.None);

        Assert.Equal("zh-CN", loaded.Application.Language);
        Assert.Equal("Xml", loaded.Application.DefaultSaveFormat);
        Assert.Equal(ShortcutSettings.Default, loaded.Shortcuts);
        Assert.Equal(BrowserSettingsCodec.StorageKey, interop.SettingsReadKey);
        Assert.Equal(0, interop.SettingsWriteCount);
        Assert.Equal(legacySettings, interop.SettingsJson);
    }

    [Theory]
    [InlineData("zh-Hans-CN", "zh-CN")]
    [InlineData("ja-JP", "ja-JP")]
    [InlineData("en-GB", "en-US")]
    [InlineData("de-DE", "en-US")]
    public async Task FirstRunUsesBrowserLanguageWithoutWritingSettings(string browserLanguage, string expected)
    {
        var interop = new FakeBrowserInterop();
        await using var store = new BrowserSettingsStore(interop, browserLanguage);
        Assert.Equal(expected, (await store.LoadAsync(CancellationToken.None)).Application.Language);
        Assert.Equal(0, interop.SettingsWriteCount);
    }

    [Fact]
    public async Task MissingDataUsesDefaultsAndInvalidDocumentsAreRejectedWithoutRewrite()
    {
        var interop = new FakeBrowserInterop();
        await using var store = new BrowserSettingsStore(interop);

        var normalizedDefaults = ChapterToolSettings.Normalize(ChapterToolSettings.Default);
        var expected = normalizedDefaults with
        {
            Application = normalizedDefaults.Application with { Language = "en-US" }
        };
        Assert.Equal(expected, await store.LoadAsync(CancellationToken.None));
        interop.SettingsJson = "not json";
        await Assert.ThrowsAsync<InvalidDataException>(async () => await store.LoadAsync(CancellationToken.None));
        interop.SettingsJson = "{\"schemaVersion\":99}";
        await Assert.ThrowsAsync<InvalidDataException>(async () => await store.LoadAsync(CancellationToken.None));
        Assert.Equal(0, interop.SettingsWriteCount);
    }

    [Fact]
    public async Task SaveAndAggregateUpdateUseTheCurrentSchemaAndPreserveUnchangedFields()
    {
        var interop = new FakeBrowserInterop();
        await using var store = new BrowserSettingsStore(interop);
        var initial = ChapterToolSettings.Default with
        {
            Application = ChapterToolSettings.Default.Application with
            {
                Language = "en-US",
                SavingPath = "/desktop/output",
                MkvToolnixPath = "/desktop/mkvmerge",
            },
        };

        await store.SaveAsync(initial, CancellationToken.None);
        await store.UpdateAsync(
            current => current with { Theme = current.Theme with { PresetId = "solarized-dark" } },
            CancellationToken.None);

        var restored = await store.LoadAsync(CancellationToken.None);
        Assert.Equal("en-US", restored.Application.Language);
        Assert.Null(restored.Application.SavingPath);
        Assert.Null(restored.Application.MkvToolnixPath);
        Assert.Equal("solarized-dark", restored.Theme.PresetId);
        Assert.Equal(BrowserSettingsCodec.StorageKey, interop.SettingsWriteKey);
        Assert.Equal(2, interop.SettingsWriteCount);
        using var document = JsonDocument.Parse(interop.SettingsJson!);
        Assert.Equal(BrowserSettingsCodec.SchemaVersion, document.RootElement.GetProperty("schemaVersion").GetInt32());
    }

    [Fact]
    public async Task BrowserStorageReadAndWriteDenialsAreReportedAsIoFailures()
    {
        var interop = new FakeBrowserInterop();
        await using var store = new BrowserSettingsStore(interop);

        interop.FailSettingsRead = true;
        await Assert.ThrowsAsync<IOException>(async () => await store.LoadAsync(CancellationToken.None));
        interop.FailSettingsRead = false;
        interop.FailSettingsWrite = true;
        await Assert.ThrowsAsync<IOException>(async () =>
            await store.SaveAsync(ChapterToolSettings.Default, CancellationToken.None));
        Assert.Equal(0, interop.SettingsWriteCount);
    }
}
