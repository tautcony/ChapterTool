using System.Runtime.Versioning;
using ChapterTool.Contracts.Configuration;
using ChapterTool.Contracts.PlatformPorts;
using ChapterTool.Core.Localization;

namespace ChapterTool.Wasm.Services;

[SupportedOSPlatform("browser")]
public sealed class BrowserStartupSettingsLoader(
    ISettingsStore<ChapterToolSettings> settingsStore,
    Action<Exception>? reportReadFailure = null,
    string defaultLanguage = UiLanguageCode.English)
{
    private readonly object gate = new();
    private Task<ChapterToolSettings>? initialRead;

    public ValueTask<ChapterToolSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        Task<ChapterToolSettings> load;
        lock (gate)
        {
            load = initialRead ??= ReadAndNormalizeAsync(cancellationToken);
        }

        return new ValueTask<ChapterToolSettings>(load.WaitAsync(cancellationToken));
    }

    private async Task<ChapterToolSettings> ReadAndNormalizeAsync(CancellationToken cancellationToken)
    {
        ChapterToolSettings settings;
        try
        {
            settings = await settingsStore.LoadAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException)
        {
            reportReadFailure?.Invoke(exception);
            settings = ChapterToolSettings.Default with { Application = new AppSettings(Language: defaultLanguage) };
        }

        var normalized = ChapterToolSettings.Normalize(settings);
        return normalized with
        {
            Application = normalized.Application with { Language = UiLanguageCode.Normalize(normalized.Application.Language) },
            Shortcuts = WasmShortcuts.Normalize(normalized.Shortcuts)
        };
    }
}
