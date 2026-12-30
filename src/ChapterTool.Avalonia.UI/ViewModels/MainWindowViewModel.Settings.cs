using ChapterTool.Avalonia.UI.Logging;
using Microsoft.Extensions.Logging;

namespace ChapterTool.Avalonia.UI.ViewModels;

/// <content>Contains settings loading behavior for the main window.</content>
public sealed partial class MainWindowViewModel
{
    public async ValueTask LoadSettingsAsync(CancellationToken cancellationToken)
    {
        if (SettingsStore is null)
        {
            return;
        }

        var settings = await SettingsStore.LoadAsync(cancellationToken);
        ApplyLoadedSettings(settings);
    }

    public void ApplyLoadedSettings(ChapterTool.Contracts.Configuration.ChapterToolSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ToolSession.Preferences.ApplyLoadedSettings(settings.Application);
        SetShortcutSettings(settings.Shortcuts);
        Logger.SettingsLoaded(
            SaveDirectory ?? string.Empty,
            UiLanguage,
            SaveFormat,
            EditingOptions.FrameDisplay,
            FrameAccuracyTolerance,
            XmlLanguage);
        NotifyStateChanged();
    }

}
