using Avalonia.Controls;
using Avalonia.Threading;
using ChapterTool.Avalonia.UI.ViewModels;
using ChapterTool.Avalonia.UI.Views;

namespace ChapterTool.Avalonia.Views;

/// <content>Handles window close requests and unsaved changes.</content>
public sealed partial class MainWindow
{
    private bool closeWorkflowActive;
    private bool allowClose;

    internal IMainWindowClosePrompt ClosePrompt { get; set; } = new MainWindowClosePrompt();

    private void OnClosing(object? sender, WindowClosingEventArgs args)
    {
        if (allowClose)
        {
            return;
        }

        if (closeWorkflowActive)
        {
            args.Cancel = true;
            return;
        }

        if (DataContext is not MainWindowViewModel viewModel)
        {
            return;
        }

        if (!viewModel.RequiresDesktopCloseDecision)
        {
            return;
        }

        args.Cancel = true;
        closeWorkflowActive = true;
        _ = ProcessCloseRequestAsync(viewModel, viewModel.CaptureCloseRequestState());
    }

    private async Task ProcessCloseRequestAsync(MainWindowViewModel viewModel, MainWindowCloseRequestState requestState)
    {
        var closeScheduled = false;
        try
        {
            var decision = await ClosePrompt.ShowAsync(
                this,
                viewModel.HasUnexportedContentAcrossTracks,
                viewModel.IsContentPreviewPending,
                CancellationToken.None);
            switch (decision)
            {
                case DesktopCloseDecision.Cancel:
                    return;
                case DesktopCloseDecision.DiscardAndClose:
                    if (!viewModel.IsCloseRequestStateCurrent(requestState))
                    {
                        viewModel.ReportCloseRequestStateChanged();
                        return;
                    }

                    ScheduleCloseAfterDecision(viewModel, requestState, requireAllTracksExported: false);
                    closeScheduled = true;
                    return;
                case DesktopCloseDecision.ExportAndClose:
                    var result = await viewModel.ExportForCloseAsync(requestState, CancellationToken.None);
                    if (result == CloseExportResult.Exported)
                    {
                        ScheduleCloseAfterDecision(viewModel, requestState, requireAllTracksExported: true);
                        closeScheduled = true;
                    }
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            // A canceled export leaves the existing window and session intact.
        }
        catch (Exception exception)
        {
            viewModel.ReportCloseExportFailure(exception);
        }
        finally
        {
            if (!closeScheduled)
            {
                closeWorkflowActive = false;
            }
        }
    }

    private void ScheduleCloseAfterDecision(
        MainWindowViewModel viewModel,
        MainWindowCloseRequestState requestState,
        bool requireAllTracksExported)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (!ReferenceEquals(DataContext, viewModel)
                || !viewModel.IsCloseRequestStateCurrent(requestState)
                || (requireAllTracksExported && viewModel.HasUnexportedContentAcrossTracks))
            {
                viewModel.ReportCloseRequestStateChanged();
                closeWorkflowActive = false;
                return;
            }

            allowClose = true;
            Close();
            if (IsVisible)
            {
                allowClose = false;
            }
            closeWorkflowActive = false;
        }, DispatcherPriority.Background);
    }
}

internal enum DesktopCloseDecision
{
    Cancel,
    DiscardAndClose,
    ExportAndClose,
}

internal interface IMainWindowClosePrompt
{
    ValueTask<DesktopCloseDecision> ShowAsync(
        Window owner,
        bool hasUnexportedContent,
        bool hasPendingCandidate,
        CancellationToken cancellationToken);
}

internal sealed class MainWindowClosePrompt : IMainWindowClosePrompt
{
    internal Window? ActiveDialog { get; private set; }

    public async ValueTask<DesktopCloseDecision> ShowAsync(
        Window owner,
        bool hasUnexportedContent,
        bool hasPendingCandidate,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (owner.DataContext is not MainWindowViewModel viewModel)
        {
            return DesktopCloseDecision.Cancel;
        }

        var localizer = viewModel.Localizer;
        var dialog = new ConfirmationDialog(new ConfirmationDialogOptions(
            Title: localizer.GetString("CloseGuard.Title"),
            Message: localizer.GetString(hasUnexportedContent
                ? "CloseGuard.Message"
                : "CloseGuard.PendingOnlyMessage"),
            PrimaryText: localizer.GetString("CloseGuard.ExportAndClose"),
            CancelText: localizer.GetString("CloseGuard.Cancel"),
            DestructiveText: localizer.GetString("CloseGuard.DiscardAndClose"),
            NoteText: hasPendingCandidate ? localizer.GetString("CloseGuard.PendingCandidateNote") : null,
            PrimaryName: "CloseGuard.ExportAndClose",
            CancelName: "CloseGuard.Cancel",
            DestructiveName: "CloseGuard.DiscardAndClose"));
        ActiveDialog = dialog;
        try
        {
            var choice = await dialog.ShowDialog<ConfirmationDialogChoice>(owner);
            return choice switch
            {
                ConfirmationDialogChoice.Primary => DesktopCloseDecision.ExportAndClose,
                ConfirmationDialogChoice.Destructive => DesktopCloseDecision.DiscardAndClose,
                _ => DesktopCloseDecision.Cancel,
            };
        }
        finally
        {
            ActiveDialog = null;
        }
    }
}
