using System.Runtime.Versioning;
using Avalonia.Headless.XUnit;
using ChapterTool.Avalonia.Headless.Tests.Headless;
using ChapterTool.Contracts.Configuration;
using ChapterTool.Wasm.Services;

namespace ChapterTool.Avalonia.Headless.Tests.Headless;

[Collection(AvaloniaHeadlessTestCollection.Name)]
[SupportedOSPlatform("browser")]
public sealed class BrowserFontLoadCoordinatorHeadlessTests
{
    [AvaloniaFact]
    public async Task ReadinessRetriesAndOptionalFailureDoNotChangeDocumentOrHistory()
    {
        using var host = new MainWindowHeadlessTestHost();
        var rowsBefore = host.ViewModel.Rows
            .Select(static row => (row.TrackId, row.ChapterId, row.Chapter.StartTime.Ticks, row.Name))
            .ToArray();
        var historyBefore = host.ViewModel.HistoryEntries
            .Select(static entry => (entry.Id, entry.IsCurrent))
            .ToArray();
        var undoDescriptionBefore = host.ViewModel.UndoDescription;
        var requiredAttempts = 0;
        var coordinator = new BrowserFontLoadCoordinator(
            new FontSettings("Noto Sans", "Iosevka"),
            _ =>
            {
                if (++requiredAttempts == 1)
                {
                    throw new IOException("required fonts unavailable");
                }

                return ValueTask.CompletedTask;
            },
            (_, _) => ValueTask.FromException(new IOException("optional font unavailable")),
            _ => { });

        var failed = await coordinator.EnsureRequiredFontsAsync();
        Assert.False(failed.Succeeded);
        Assert.False(coordinator.IsReady);

        var retried = await coordinator.RetryRequiredFontsAsync();
        Assert.True(retried.Succeeded);
        Assert.True(coordinator.IsReady);

        var active = coordinator.ActivePreferences;
        var draft = new FontSettings("Noto Sans CJK JP", "Iosevka");
        var optional = await coordinator.TryApplyDraftPreferencesAsync(draft);
        Assert.False(optional.Succeeded);
        Assert.Equal(active, coordinator.ActivePreferences);
        Assert.Equal(draft, coordinator.DraftPreferences);

        Assert.Equal(rowsBefore, host.ViewModel.Rows
            .Select(static row => (row.TrackId, row.ChapterId, row.Chapter.StartTime.Ticks, row.Name))
            .ToArray());
        Assert.Equal(historyBefore, host.ViewModel.HistoryEntries
            .Select(static entry => (entry.Id, entry.IsCurrent))
            .ToArray());
        Assert.Equal(undoDescriptionBefore, host.ViewModel.UndoDescription);
    }
}
