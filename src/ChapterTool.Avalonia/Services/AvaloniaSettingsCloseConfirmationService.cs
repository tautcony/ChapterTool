using Avalonia.Controls;

using ChapterTool.Avalonia.UI.Localization;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Avalonia.UI.Views;

namespace ChapterTool.Avalonia.Services;

public sealed class AvaloniaSettingsCloseConfirmationService(IAppLocalizer localizer) : ISettingsCloseConfirmationService
{
    public async ValueTask<SettingsCloseResult> ConfirmCloseAsync(
        Window owner,
        SettingsCloseRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var dialog = new ConfirmationDialog(new ConfirmationDialogOptions(
            Title: localizer.GetString("Settings.Unsaved.Title"),
            Message: localizer.GetString("Settings.Unsaved.Message"),
            PrimaryText: localizer.GetString("Common.Save"),
            CancelText: localizer.GetString("Common.Cancel"),
            DestructiveText: localizer.GetString("Settings.Unsaved.Discard"),
            PrimaryName: "Settings.CloseConfirmation.Save",
            CancelName: "Settings.CloseConfirmation.Cancel",
            DestructiveName: "Settings.CloseConfirmation.Discard"));

        var choice = await dialog.ShowDialog<ConfirmationDialogChoice>(owner);
        cancellationToken.ThrowIfCancellationRequested();
        return choice switch
        {
            ConfirmationDialogChoice.Primary => new SettingsCloseResult(SettingsCloseAction.Save),
            ConfirmationDialogChoice.Destructive => new SettingsCloseResult(SettingsCloseAction.Discard),
            _ => new SettingsCloseResult(SettingsCloseAction.Cancel),
        };
    }
}
