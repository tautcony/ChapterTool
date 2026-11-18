using System.Runtime.Versioning;
using ChapterTool.Contracts.Configuration;
using ChapterTool.Contracts.PlatformPorts;

namespace ChapterTool.Wasm.Services;

[SupportedOSPlatform("browser")]
public sealed class BrowserStartupSettingsLoader(
    ISettingsStore<ChapterToolSettings> settingsStore,
    Action<Exception>? reportReadFailure = null)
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
            settings = ChapterToolSettings.Default;
        }

        var normalized = ChapterToolSettings.Normalize(settings);
        return normalized with
        {
            Application = normalized.Application with { Language = "en-US" },
            Shortcuts = WasmShortcuts.Normalize(normalized.Shortcuts)
        };
    }
}
