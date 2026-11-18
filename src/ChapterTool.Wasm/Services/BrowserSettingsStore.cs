using System.Runtime.Versioning;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Contracts.Configuration;
using ChapterTool.Contracts.PlatformPorts;
using ChapterTool.Core.Localization;

namespace ChapterTool.Wasm.Services;

[SupportedOSPlatform("browser")]
public sealed class BrowserSettingsStore : ISettingsStore<ChapterToolSettings>, IAsyncDisposable
{
    private readonly SemaphoreSlim updateGate = new(1, 1);
    private readonly IBrowserInterop interop;

    public BrowserSettingsStore(IBrowserInterop? interop = null) => this.interop = interop ?? new BrowserInterop();

    public async ValueTask<ChapterToolSettings> LoadAsync(CancellationToken cancellationToken)
    {
        await updateGate.WaitAsync(cancellationToken);
        try
        {
            var normalized = ChapterToolSettings.Normalize(await LoadCoreAsync(cancellationToken));
            return normalized with
            {
                Application = normalized.Application with { Language = UiLanguageCode.English }
            };
        }
        finally
        {
            updateGate.Release();
        }
    }

    public async ValueTask SaveAsync(ChapterToolSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        await updateGate.WaitAsync(cancellationToken);
        try
        {
            await WriteCoreAsync(settings, cancellationToken);
        }
        finally
        {
            updateGate.Release();
        }
    }

    public async ValueTask UpdateAsync(
        Func<ChapterToolSettings, ChapterToolSettings> update,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);
        await updateGate.WaitAsync(cancellationToken);
        try
        {
            var current = await LoadCoreAsync(cancellationToken);
            var updated = update(current) ?? throw new InvalidOperationException("The settings update returned null.");
            await WriteCoreAsync(updated, cancellationToken);
        }
        finally
        {
            updateGate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        updateGate.Dispose();
    }

    private async ValueTask<ChapterToolSettings> LoadCoreAsync(CancellationToken cancellationToken)
    {
        string? json;
        try
        {
            json = await interop.ReadSettingsAsync(BrowserSettingsCodec.StorageKey, cancellationToken);
        }
        catch (IOException exception)
        {
            throw new IOException("The browser could not read saved settings.", exception);
        }

        if (json is null)
        {
            return ChapterToolSettings.Default;
        }

        if (!BrowserSettingsCodec.TryDeserialize(json, out var settings))
        {
            throw new InvalidDataException("The browser settings document is invalid or uses an unsupported schema.");
        }

        return settings;
    }

    private async ValueTask WriteCoreAsync(ChapterToolSettings settings, CancellationToken cancellationToken)
    {
        var json = BrowserSettingsCodec.Serialize(settings);
        try
        {
            await interop.WriteSettingsAsync(BrowserSettingsCodec.StorageKey, json, cancellationToken);
        }
        catch (IOException exception)
        {
            throw new IOException("The browser could not save settings.", exception);
        }
    }
}
