using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Avalonia.UI.Workflows;
using ChapterTool.Core.Diagnostics;
using ChapterTool.Core.Exporting;
using ChapterTool.Core.Importing;
using ChapterTool.Core.Session;
using Microsoft.Extensions.Logging;

namespace ChapterTool.Avalonia.UI.ViewModels;

/// <summary>Contains chapter load and save behavior for the main window.</summary>
public sealed partial class MainWindowViewModel
{
    /// <summary>
    /// Loads a chapter name template selected by the host.
    /// Owns decoding, naming mode, status, and failure handling.
    /// </summary>
    public async ValueTask LoadChapterNameTemplateAsync(ChapterTextDocument document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.Content.Length == 0)
        {
            SetStatus("Status.TemplateLoadFailed", ("path", document.FileName));
            return;
        }

        var previousText = ChapterNameTemplateText;
        var previousStatus = ChapterNameTemplateStatus;
        var previousMode = ChapterNameModeIndex;
        var previousAutoGenerateNames = AutoGenerateNames;

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var text = ChapterTextDocumentReader.Decode(document);
            if (string.IsNullOrWhiteSpace(text))
            {
                SetStatus("Status.TemplateLoadFailed", ("path", document.FileName));
                Log(LogLevel.Warning, $"Failed to load chapter name template from '{document.FileName}': file is empty", "Template",
                    ("path", document.FileName), ("reason", "empty"));
                return;
            }

            ChapterNameTemplateText = text;
            ChapterNameTemplateStatus = document.FileName;
            ChapterNameModeIndex = 2;
            SetStatus("Status.TemplateLoaded", ("name", ChapterNameTemplateStatus));
            Log(LogLevel.Information, $"Loaded chapter name template '{ChapterNameTemplateStatus}'", "Template",
                ("name", ChapterNameTemplateStatus));

            if (CurrentInfo is not null)
            {
                PreviewLoadedTemplateNames();
                SetStatus("Status.TemplateLoaded", ("name", ChapterNameTemplateStatus));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Restore mode first: a non-template mode clears template fields in the mode setter.
            ChapterNameModeIndex = previousMode;
            AutoGenerateNames = previousAutoGenerateNames;
            ChapterNameTemplateText = previousText;
            ChapterNameTemplateStatus = previousStatus;

            SetStatus("Status.TemplateLoadFailed", ("path", document.FileName));
            Log(LogLevel.Warning, $"Failed to load chapter name template '{document.FileName}': {exception.Message}", "Template",
                technicalDetail: exception.Message, ("path", document.FileName));
        }
    }

    private void PreviewLoadedTemplateNames()
    {
        pendingContentPreview = PrepareTemplateNamesOperation(autoGenerateNames: false, useTemplateNames: true);
        ExpressionPreviewText = BuildExpressionPreviewText(pendingContentPreview, Localizer);
        OnPropertyChanged(nameof(IsContentPreviewPending));
        OnPropertyChanged(nameof(CanPreviewContentOptions));
        OnPropertyChanged(nameof(CanApplyContentPreview));
        OnPropertyChanged(nameof(CanRefreshContentPreview));
        ApplyContentPreviewCommand.RaiseCanExecuteChanged();
        RefreshContentPreviewCommand.RaiseCanExecuteChanged();
        CancelContentPreviewCommand.RaiseCanExecuteChanged();
    }

    private ValueTask LoadPathAsync(string path, CancellationToken cancellationToken) =>
        LoadSourceAsync(new LocalPathChapterSource(path), cancellationToken);

    private async ValueTask LoadSourceAsync(ChapterSourceDocument source, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(source.DisplayName))
        {
            SetStatus("Status.NoSourceSelected");
            Log(LogLevel.Information, "Load source skipped: no source selected", "Load",
                ("displayName", source.DisplayName));
            NotifyStateChanged();
            return;
        }

        var sourcePath = source is LocalPathChapterSource localSource ? localSource.NormalizedPath : source.DisplayName;
        Log(LogLevel.Information, $"Loading source: path='{sourcePath}'", "Load",
            ("path", sourcePath), ("displayName", source.DisplayName));
        Progress = 0.05;
        SetProgressStatus(ChapterImportProgressPhase.LoadingSource);
        var outcome = await loadSaveWorkflow.LoadAsync(source, update =>
        {
            Progress = Math.Clamp(update.Fraction ?? Progress, 0, 0.98);
            SetProgressStatus(update.Phase);
        }, cancellationToken, () => CreateSessionReplacementRequest(source), ConfirmSessionReplacementAsync);
        switch (outcome.State)
        {
            case LoadWorkflowState.Stale:
                return;
            case LoadWorkflowState.EmptyPath:
                SetStatus("Status.NoSourceSelected");
                Log(LogLevel.Information, "Load source skipped: no source selected", "Load",
                    ("displayName", source.DisplayName));
                NotifyStateChanged();
                return;
            case LoadWorkflowState.Cancelled:
                SetStatus("Status.SessionReplacementCanceled");
                ClearProgressStatus();
                Progress = 0;
                NotifyStateChanged();
                return;
            case LoadWorkflowState.Failed:
            case LoadWorkflowState.Succeeded:
                break;
            default:
                throw new ArgumentOutOfRangeException();
        }

        var result = outcome.Result!;
        LogImportSummary("Load", result);
        if (outcome.State == LoadWorkflowState.Failed)
        {
            SetStatus("Status.LoadFailed", diagnostic: result.Diagnostics.FirstOrDefault());
            ClearProgressStatus();
            Progress = 0;
            LogImportDiagnostics("Load", result.Diagnostics);
            NotifyStateChanged();
            return;
        }

        var session = outcome.Session!;
        SourcePath = source is LocalPathChapterSource local ? local.Path : source.DisplayName;
        OnPropertyChanged(nameof(CurrentPath));
        OnPropertyChanged(nameof(DisplayPath));
        ApplyClipSessionUi(session, selectIndex: session.SelectedIndex);
        SetStatus(Rows.Count == 1 ? "Status.LoadedChapter" : "Status.LoadedChapters", ("count", Rows.Count));
        ClearProgressStatus();
        Progress = 1;
        LogImportDiagnostics("Load", result.Diagnostics);
        NotifyStateChanged();
    }

    private async ValueTask SaveAsync(string? directoryOverride, CancellationToken cancellationToken)
    {
        await SaveWithResultAsync(directoryOverride, cancellationToken);
    }

    private async ValueTask<ChapterExportResult?> SaveWithResultAsync(string? directoryOverride, CancellationToken cancellationToken)
    {
        if (CurrentInfo is null)
        {
            return null;
        }

        var directory = ResolveSaveDirectory(directoryOverride);
        var chapterSet = workspaceContentRows.GetCurrentChapterSet();
        var entries = Workspace.CreateSerializationOptions();
        Log(LogLevel.Information,
            $"Saving chapters: format={entries.Format}, directory='{directory ?? string.Empty}', source='{CurrentInfo.SourceName ?? string.Empty}', " +
            $"chapters={chapterSet.Chapters.Count}, expression='{Expression}', " +
            $"xmlLanguage='{entries.XmlLanguage ?? string.Empty}', encoding={entries.TextEncoding}, bom={entries.EmitBom}",
            "Save",
            ("format", entries.Format),
            ("directory", directory ?? string.Empty),
            ("source", CurrentInfo.SourceName ?? string.Empty),
            ("chapters", chapterSet.Chapters.Count),
            ("expression", Expression),
            ("xmlLanguage", entries.XmlLanguage ?? string.Empty),
            ("encoding", entries.TextEncoding),
            ("bom", entries.EmitBom));
        var exportSnapshot = Workspace.CaptureExportSnapshot(chapterSet, entries, Workspace.CurrentTrackIndex);
        var result = await loadSaveWorkflow.SaveAsync(chapterSet, entries, directory, cancellationToken);
        if (result.Success && exportSnapshot is not null)
        {
            Workspace.RecordSuccessfulExport(exportSnapshot);
        }

        ApplySaveStatus(result);
        LogDiagnostics("Save", result.Diagnostics);
        NotifyStateChanged();
        return result;
    }

    private void ApplySaveStatus(ChapterExportResult result)
    {
        if (result.Success)
        {
            var saved = result.Diagnostics.LastOrDefault(static diagnostic => diagnostic.Code == ChapterDiagnosticCode.Saved);
            if (saved is not null)
            {
                SetStatus(null, saved);
                return;
            }

            SetStatus("Status.Saved");
            return;
        }

        var failure = result.Diagnostics.LastOrDefault(static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Error)
            ?? result.Diagnostics.LastOrDefault();
        SetStatus("Status.SaveFailed", failure);
    }

    internal string? ResolveSaveDirectory(string? directoryOverride) =>
        Capabilities.OutputMode == RuntimeOutputMode.Directory
            ? ChapterSaveDirectory.Resolve(directoryOverride, SaveDirectory, CurrentPath)
            : null;

    private ValueTask AppendMplsAsync(string path, CancellationToken cancellationToken) =>
        AppendSourceAsync(new LocalPathChapterSource(path), cancellationToken);

    private async ValueTask AppendSourceAsync(ChapterSourceDocument source, CancellationToken cancellationToken)
    {
        if (Workspace.ClipSession is null)
        {
            SetStatus("Status.NoCurrentMplsGroup");
            Log(LogLevel.Information, "Append MPLS skipped: no active MPLS group", "Append");
            NotifyStateChanged();
            return;
        }

        var sourcePath = source is LocalPathChapterSource localSource ? localSource.NormalizedPath : source.DisplayName;
        Log(LogLevel.Information,
            $"Appending MPLS: path='{sourcePath}', currentEntries={Workspace.ClipSession.ClipOptions.Count}, currentChapters={CurrentInfo?.Chapters.Count ?? 0}",
            "Append",
            ("path", sourcePath), ("displayName", source.DisplayName),
            ("currentEntries", Workspace.ClipSession.ClipOptions.Count), ("currentChapters", CurrentInfo?.Chapters.Count ?? 0));
        var outcome = await loadSaveWorkflow.AppendAsync(source, cancellationToken);
        switch (outcome.State)
        {
            case AppendWorkflowState.Stale:
                return;
            case AppendWorkflowState.NoSession:
                SetStatus("Status.NoCurrentMplsGroup");
                Log(LogLevel.Information, "Append MPLS skipped: no active MPLS group", "Append");
                NotifyStateChanged();
                return;
            case AppendWorkflowState.FailedLoad:
            case AppendWorkflowState.FailedTransition:
            case AppendWorkflowState.Succeeded:
                break;
            default:
                throw new ArgumentOutOfRangeException();
        }

        var result = outcome.ImportResult!;
        LogImportSummary("Append load", result);
        if (outcome.State == AppendWorkflowState.FailedLoad)
        {
            SetStatus("Status.AppendFailed", diagnostic: result.Diagnostics.FirstOrDefault());
            LogImportDiagnostics("Append load", result.Diagnostics);
            NotifyStateChanged();
            return;
        }

        var transition = outcome.Transition!;
        if (outcome.State == AppendWorkflowState.FailedTransition)
        {
            SetStatus(null, diagnostic: transition.EditResult.Diagnostics.FirstOrDefault());
            LogDiagnostics("Append edit", transition.EditResult.Diagnostics);
            NotifyStateChanged();
            return;
        }

        ApplyClipSessionUi(outcome.Session!, selectIndex: 0);
        SetStatus("Status.AppendedMplsSegments", ("count", result.Groups[0].Entries.Count));
        LogImportDiagnostics("Append load", result.Diagnostics);
        NotifyStateChanged();
    }

}
