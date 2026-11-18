using Avalonia.Controls;
using ChapterTool.Avalonia.UI.PlatformPorts;

namespace ChapterTool.Avalonia.Services;

public interface ISettingsCloseConfirmationService
{
    ValueTask<SettingsCloseResult> ConfirmCloseAsync(
        Window owner,
        SettingsCloseRequest request,
        CancellationToken cancellationToken);
}
