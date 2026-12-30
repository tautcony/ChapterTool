using System.Collections.Specialized;
using ChapterTool.Avalonia.UI.Localization;
using ChapterTool.Avalonia.UI.Workflows;
using ChapterTool.Core.Models;
using ChapterTool.Core.Session;
using ChapterTool.Core.Transform;
using Microsoft.Extensions.Logging;

namespace ChapterTool.Avalonia.UI.ViewModels;

/// <content>Contains chapter editing and clip-selection behavior for the main window.</content>
public sealed partial class MainWindowViewModel
{
    private void SelectClip(int index, bool logSelection = true)
    {
        if (Workspace.ClipSession is null || index < 0 || index >= ClipOptions.Count)
        {
            return;
        }

        if (!ClipEditingCoordinator.SelectClip(index))
        {
            return;
        }
        InvalidatePendingContentPreview();
        SelectedClipIndex = Workspace.ClipSession.SelectedIndex;
        if (CurrentInfo is null)
        {
            return;
        }

        if (logSelection)
        {
            var label = ClipOptions[index].DisplayName;
            var source = CurrentInfo.SourceName ?? string.Empty;
            var sourceType = ChapterImportFormats.DisplayName(CurrentInfo.ImportFormat);
            var fps = $"{CurrentInfo.FrameRate.ToDecimal():0.###}";
            Log($"Selected source option: index={index}, label='{label}', source='{source}', sourceType={sourceType}, chapters={CurrentInfo.Chapters.Count}, fps={fps}",
                "Edit",
                ("index", index), ("label", label), ("source", source), ("sourceType", sourceType),
                ("chapters", CurrentInfo.Chapters.Count), ("fps", fps));
        }

        SelectedFrameRateOption = frameRateService.FindByRate(CurrentInfo.FrameRate);
        displayOptionCoordinator.SetContentRate(CurrentInfo.FrameRate, FrameRateDisplayOptions);
        SetSelectedFrameRateIndexSilent(ComboIndexFor(SelectedFrameRateOption));
        ApplyFrameInfo(logSelection);
    }

    private async ValueTask EditCell(object? parameter, EditKind kind)
    {
        if (!CanEditRows || CurrentInfo is null || parameter is not ChapterCellEdit edit)
        {
            return;
        }

        var previous = OldCellValue(edit, kind);
        var preview = ClipEditingCoordinator.Edit(edit, kind switch
        {
            EditKind.Time => ChapterEditKind.Time,
            EditKind.Name => ChapterEditKind.Name,
            EditKind.Frame => ChapterEditKind.Frame,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        }, ComputationFrameRate);
        var outcome = await ClipEditingCoordinator.ApplyCandidateAsync(preview);
        ApplyContentOutcome(outcome, $"Edit {kind.ToString().ToLowerInvariant()}: row={edit.Index}, value='{edit.Value}', previous='{previous}'");
    }

    private string OldCellValue(ChapterCellEdit edit, EditKind kind)
    {
        var chapters = CurrentInfo?.Chapters ?? [];
        if (edit.Index < 0 || edit.Index >= chapters.Count)
        {
            return string.Empty;
        }

        var chapter = chapters[edit.Index];
        return kind switch
        {
            EditKind.Time => timeFormatter.Format(chapter.StartTime),
            EditKind.Name => chapter.Name,
            EditKind.Frame => chapter.FramesInfo,
            _ => string.Empty
        };
    }

    private void CombineSegments()
    {
        if (Workspace.ClipSession is null)
        {
            return;
        }

        var originalGroup = Workspace.ClipSession.OriginalGroup;
        var wasCombined = Workspace.ClipSession.IsCombined;
        var beforeCount = wasCombined
            ? CurrentInfo?.Chapters.Count ?? 0
            : originalGroup.Entries.Sum(static entry => entry.ChapterSet.Chapters.Count);

        var transition = ClipEditingCoordinator.ToggleCombine();
        if (!transition.Succeeded || transition.Session is null)
        {
            SetStatus(null, transition.EditResult.Diagnostics.FirstOrDefault());
            return;
        }

        ApplyClipSessionUi(transition.Session, selectIndex: transition.Session.SelectedIndex);
        SetStatus("Status.Updated");

        var afterCount = CurrentInfo?.Chapters.Count ?? 0;
        if (transition.Restored)
        {
            var action = CombineActionText("Split by boundaries", Workspace.ClipSession.OriginalGroup);
            Log($"{action}: chapters {beforeCount} -> {afterCount}", "Edit",
                ("action", action), ("before", beforeCount), ("after", afterCount));
        }
        else
        {
            var action = CombineActionText("Combine segments", originalGroup);
            Log($"{action}: chapters {beforeCount} -> {afterCount}", "Edit",
                ("action", action), ("before", beforeCount), ("after", afterCount));
        }

        NotifyStateChanged();
    }

    private static string CombineActionText(string verb, ChapterImportSource group)
    {
        var sourceType = ChapterImportFormats.DisplayName(group.Entries[0].ChapterSet.ImportFormat);
        return $"{verb}: entries={group.Entries.Count}, sourceType={sourceType}";
    }

    internal void ApplyContentOutcome(TransactionOutcome outcome, string action)
    {
        if (outcome.Kind is not (TransactionOutcomeKind.Committed or TransactionOutcomeKind.NoChange))
        {
            // Cell editors bind directly to the row. Rebuild it after a rejected edit so
            // invalid draft text cannot remain visible as if it had been committed.
            RefreshRows();
            StatusText = outcome.Errors.FirstOrDefault() ?? outcome.Kind.ToString();
            Log(LogLevel.Warning, $"{action} rejected: {StatusText}", "Edit", ("action", action), ("outcome", outcome.Kind.ToString()));
            NotifyStateChanged();
            return;
        }

        if (CurrentInfo is null)
        {
            return;
        }

        SetStatus("Status.Updated");
        Log($"{action}: chapters={CurrentInfo.Chapters.Count}, outcome={outcome.Kind}", "Edit",
            ("action", action), ("chapters", CurrentInfo.Chapters.Count), ("outcome", outcome.Kind));
        RefreshRows();
        NotifyStateChanged();
    }

    internal ChapterContentPreview PrepareExpressionOperation(string expression) =>
        ClipEditingCoordinator.PrepareCandidate("Apply expression", document =>
            ClipEditingCoordinator.CandidateBuilder.ApplyExpression(
                document,
                string.IsNullOrWhiteSpace(expression) ? "t" : expression,
                SelectedFrameRateOption.IsValid ? SelectedFrameRateOption.Rate : null),
            new HistoryOperationDescriptor("expression.apply",
            [
                new HistoryOperationParameter("script", string.IsNullOrWhiteSpace(expression) ? "t" : expression),
                new HistoryOperationParameter("targetScope", "track"),
                new HistoryOperationParameter("trackId", Workspace.ContentSession?.Snapshot.Document.Tracks.ElementAtOrDefault(Workspace.CurrentTrackIndex)?.Id.ToString()),
                new HistoryOperationParameter("trackName", Workspace.ContentSession?.Snapshot.Document.Tracks.ElementAtOrDefault(Workspace.CurrentTrackIndex)?.Name),
                new HistoryOperationParameter("targetChapterIds", CaptureCurrentTrackChapterIds()),
                new HistoryOperationParameter("displayFps", DisplayFrameRate.ToString(System.Globalization.CultureInfo.InvariantCulture), "decimal")
            ]));

    private ChapterContentPreview PrepareMainExpressionOperation(string expression) =>
        ClipEditingCoordinator.PrepareCandidate("Apply expression", document =>
            ClipEditingCoordinator.CandidateBuilder.ApplyOutputOptions(
                document,
                Workspace.OperationDrafts.AutoGenerateNames,
                Workspace.OperationDrafts.UseTemplateNames,
                Workspace.OperationDrafts.ChapterNameTemplateText,
                Workspace.OperationDrafts.OrderShift,
                applyExpression: true,
                expression),
            new HistoryOperationDescriptor("expression.apply",
            [
                new HistoryOperationParameter("script", string.IsNullOrWhiteSpace(expression) ? "t" : expression),
                new HistoryOperationParameter("targetScope", "track"),
                new HistoryOperationParameter("trackId", Workspace.ContentSession?.Snapshot.Document.Tracks.ElementAtOrDefault(Workspace.CurrentTrackIndex)?.Id.ToString()),
                new HistoryOperationParameter("trackName", Workspace.ContentSession?.Snapshot.Document.Tracks.ElementAtOrDefault(Workspace.CurrentTrackIndex)?.Name),
                new HistoryOperationParameter("targetChapterIds", CaptureCurrentTrackChapterIds()),
                new HistoryOperationParameter("displayFps", DisplayFrameRate.ToString(System.Globalization.CultureInfo.InvariantCulture), "decimal"),
                new HistoryOperationParameter("autoGenerateNames", Workspace.OperationDrafts.AutoGenerateNames.ToString(), "boolean"),
                new HistoryOperationParameter("useTemplateNames", Workspace.OperationDrafts.UseTemplateNames.ToString(), "boolean"),
                new HistoryOperationParameter("template", Workspace.OperationDrafts.ChapterNameTemplateText),
                new HistoryOperationParameter("orderShift", Workspace.OperationDrafts.OrderShift.ToString(System.Globalization.CultureInfo.InvariantCulture), "integer")
            ]));

    internal ChapterContentPreview PrepareTemplateNamesOperation(bool autoGenerateNames, bool useTemplateNames) =>
        ClipEditingCoordinator.PrepareCandidate("Apply template names", document =>
            ClipEditingCoordinator.CandidateBuilder.ApplyOutputOptions(
                document,
                autoGenerateNames,
                useTemplateNames,
                Workspace.OperationDrafts.ChapterNameTemplateText,
                orderShift: 0,
                applyExpression: false,
                expression: "t"),
            new HistoryOperationDescriptor("template.apply",
            [
                new HistoryOperationParameter("autoGenerateNames", autoGenerateNames.ToString(), "boolean"),
                new HistoryOperationParameter("useTemplateNames", useTemplateNames.ToString(), "boolean"),
                new HistoryOperationParameter("targetScope", "track"),
                new HistoryOperationParameter("trackId", Workspace.ContentSession?.Snapshot.Document.Tracks.ElementAtOrDefault(Workspace.CurrentTrackIndex)?.Id.ToString()),
                new HistoryOperationParameter("trackName", Workspace.ContentSession?.Snapshot.Document.Tracks.ElementAtOrDefault(Workspace.CurrentTrackIndex)?.Name),
                new HistoryOperationParameter("targetChapterIds", CaptureCurrentTrackChapterIds()),
                new HistoryOperationParameter("template", Workspace.OperationDrafts.ChapterNameTemplateText)
            ]));

    internal ChapterContentPreview PrepareContentOptionsOperation() =>
        ClipEditingCoordinator.PrepareCandidate("Apply chapter options", document =>
            ClipEditingCoordinator.CandidateBuilder.ApplyOutputOptions(
                document,
                Workspace.OperationDrafts.AutoGenerateNames,
                Workspace.OperationDrafts.UseTemplateNames,
                Workspace.OperationDrafts.ChapterNameTemplateText,
                Workspace.OperationDrafts.OrderShift,
                applyExpression: false,
                Workspace.OperationDrafts.Expression),
            new HistoryOperationDescriptor("chapter.options-apply",
            [
                new HistoryOperationParameter("autoGenerateNames", Workspace.OperationDrafts.AutoGenerateNames.ToString(), "boolean"),
                new HistoryOperationParameter("useTemplateNames", Workspace.OperationDrafts.UseTemplateNames.ToString(), "boolean"),
                new HistoryOperationParameter("targetScope", "track"),
                new HistoryOperationParameter("trackId", Workspace.ContentSession?.Snapshot.Document.Tracks.ElementAtOrDefault(Workspace.CurrentTrackIndex)?.Id.ToString()),
                new HistoryOperationParameter("trackName", Workspace.ContentSession?.Snapshot.Document.Tracks.ElementAtOrDefault(Workspace.CurrentTrackIndex)?.Name),
                new HistoryOperationParameter("targetChapterIds", CaptureCurrentTrackChapterIds()),
                new HistoryOperationParameter("template", Workspace.OperationDrafts.ChapterNameTemplateText),
                new HistoryOperationParameter("orderShift", Workspace.OperationDrafts.OrderShift.ToString(System.Globalization.CultureInfo.InvariantCulture), "integer"),
                new HistoryOperationParameter("expression", Workspace.OperationDrafts.Expression)
            ]));

    private void RefreshContentOptionsPreview()
    {
        if (CurrentInfo is null)
        {
            return;
        }

        pendingContentPreview = PrepareContentOptionsOperation();
        OnPropertyChanged(nameof(IsContentPreviewPending));
        OnPropertyChanged(nameof(CanPreviewContentOptions));
        OnPropertyChanged(nameof(CanApplyContentPreview));
        OnPropertyChanged(nameof(CanRefreshContentPreview));
        ExpressionPreviewText = BuildExpressionPreviewText(pendingContentPreview, Localizer);
        StatusText = Localizer.GetString(pendingContentPreview.IsValid
            ? "Expression.State.Ready"
            : "Expression.State.Invalid");
        ApplyContentPreviewCommand?.RaiseCanExecuteChanged();
        CancelContentPreviewCommand?.RaiseCanExecuteChanged();
        RefreshContentPreviewCommand?.RaiseCanExecuteChanged();
    }

    internal ChapterContentPreview PrepareFrameRateOperation(
        FrameRateValue sourceFps,
        FrameRateValue targetFps) =>
        ClipEditingCoordinator.PrepareCandidate("Change chapter frame rate", document =>
            ClipEditingCoordinator.CandidateBuilder.ChangeFrameRate(
                document,
                sourceFps,
                targetFps),
            new HistoryOperationDescriptor("chapter.frame-rate-change",
            [
                new HistoryOperationParameter("targetScope", "track"),
                new HistoryOperationParameter("trackName", Workspace.ContentSession?.Snapshot.Document.Tracks.ElementAtOrDefault(Workspace.CurrentTrackIndex)?.Name),
                new HistoryOperationParameter("targetChapterIds", CaptureCurrentTrackChapterIds()),
                new HistoryOperationParameter("sourceFps", sourceFps.ToString(), sourceFps.Kind.ToString()),
                new HistoryOperationParameter("targetFps", targetFps.ToString(), targetFps.Kind.ToString())
            ]));

    private string CaptureCurrentTrackChapterIds()
    {
        var track = Workspace.ContentSession?.Snapshot.Document.Tracks.ElementAtOrDefault(Workspace.CurrentTrackIndex);
        return track is null ? string.Empty : string.Join(",", track.Chapters.Select(static chapter => chapter.Id.ToString()));
    }

    internal async ValueTask<TransactionOutcome> ApplyContentPreviewAsync(
        ChapterContentPreview preview,
        CancellationToken cancellationToken = default)
    {
        var outcome = await ClipEditingCoordinator.ApplyCandidateAsync(preview, cancellationToken);
        ApplyContentOutcome(outcome, preview.Operation);
        if (preview.Operation == "Change chapter frame rate"
            && outcome.Kind is TransactionOutcomeKind.Committed or TransactionOutcomeKind.NoChange)
        {
            ClearFrameRateReview();
        }
        if ((outcome.Kind is TransactionOutcomeKind.Committed or TransactionOutcomeKind.NoChange)
            && preview.Operation is "Apply chapter options" or "Apply template names")
        {
            Workspace.SetExpressionOperationDrafts(
                Workspace.OperationDrafts.Expression,
                applyExpression: false,
                Workspace.OperationDrafts.ExpressionPresetId,
                Workspace.OperationDrafts.ExpressionSourceName);
            Workspace.OperationDrafts.SetAutoGenerateNames(false);
            Workspace.OperationDrafts.SetUseTemplateNames(false);
            Workspace.OperationDrafts.SetOrderShift(0);
            OnPropertyChanged(nameof(AutoGenerateNames));
            OnPropertyChanged(nameof(UseTemplateNames));
            OnPropertyChanged(nameof(OrderShift));
        }

        if (preview.Operation == "Apply expression" && outcome.Kind == TransactionOutcomeKind.Conflict)
        {
            RefreshExpressionPreviewNow();
        }

        if ((outcome.Kind is TransactionOutcomeKind.Committed or TransactionOutcomeKind.NoChange)
            && preview.Operation == "Change chapter frame rate"
            && CurrentInfo is { } currentInfo)
        {
            SelectedFrameRateOption = frameRateService.FindByRate(currentInfo.FrameRate);
            displayOptionCoordinator.SetContentRate(currentInfo.FrameRate, FrameRateDisplayOptions);
            SetSelectedFrameRateIndexSilent(ComboIndexFor(SelectedFrameRateOption));
            ApplyFrameInfo(logResult: false);
            var sourceFps = preview.Before.FrameRate.ToDouble();
            var targetFps = preview.Candidate.FrameRate.ToDouble();
            var optionName = SelectedFrameRateOption.DisplayName;
            Log($"Convert to current FPS: option='{optionName}', source={sourceFps:0.###}, target={targetFps:0.###}, chapters {preview.Before.Tracks.Sum(static track => track.Chapters.Length)} -> {currentInfo.Chapters.Count}",
                "Edit",
                ("option", optionName),
                ("sourceFps", $"{sourceFps:0.###}"),
                ("targetFps", $"{targetFps:0.###}"),
                ("before", preview.Before.Tracks.Sum(static track => track.Chapters.Length)),
                ("after", currentInfo.Chapters.Count));
        }

        return outcome;
    }

    internal void CancelContentPreview(ChapterContentPreview preview)
    {
        ArgumentNullException.ThrowIfNull(preview);
        if (preview.Operation == "Change chapter frame rate")
        {
            ClearFrameRateReview();
        }
    }

    private void ScheduleExpressionPreview()
    {
        InvalidatePendingContentPreview();

        ExpressionPreviewText = Localizer.GetString("Expression.Preview.Pending");
        if (CurrentInfo is not null && !string.IsNullOrWhiteSpace(Expression))
        {
            expressionPreviewTimer.Start();
        }
        else
        {
            ExpressionPreviewText = string.Empty;
        }

        OnPropertyChanged(nameof(IsContentPreviewPending));
        OnPropertyChanged(nameof(CanPreviewContentOptions));
        OnPropertyChanged(nameof(CanApplyContentPreview));
        OnPropertyChanged(nameof(CanRefreshContentPreview));
        ApplyContentPreviewCommand?.RaiseCanExecuteChanged();
        RefreshContentPreviewCommand?.RaiseCanExecuteChanged();
        CancelContentPreviewCommand?.RaiseCanExecuteChanged();
    }

    private void InvalidatePendingContentPreview()
    {
        expressionPreviewTimer.Stop();
        if (pendingContentPreview is { } preview)
        {
            CancelContentPreview(preview);
            pendingContentPreview = null;
        }

        ExpressionPreviewText = string.Empty;
        OnPropertyChanged(nameof(IsContentPreviewPending));
        OnPropertyChanged(nameof(CanPreviewContentOptions));
        OnPropertyChanged(nameof(CanApplyContentPreview));
        OnPropertyChanged(nameof(CanRefreshContentPreview));
        ApplyContentPreviewCommand?.RaiseCanExecuteChanged();
        RefreshContentPreviewCommand?.RaiseCanExecuteChanged();
        CancelContentPreviewCommand?.RaiseCanExecuteChanged();
    }

    private void OnExpressionPreviewTimerTick(object? sender, EventArgs args)
    {
        expressionPreviewTimer.Stop();
        RefreshExpressionPreviewNow();
    }

    internal void RefreshExpressionPreviewNow()
    {
        expressionPreviewTimer.Stop();
        if (CurrentInfo is null || string.IsNullOrWhiteSpace(Expression))
        {
            ExpressionPreviewText = string.Empty;
            return;
        }

        pendingContentPreview = PrepareMainExpressionOperation(Expression);
        OnPropertyChanged(nameof(IsContentPreviewPending));
        OnPropertyChanged(nameof(CanPreviewContentOptions));
        OnPropertyChanged(nameof(CanApplyContentPreview));
        OnPropertyChanged(nameof(CanRefreshContentPreview));
        ExpressionPreviewText = BuildExpressionPreviewText(pendingContentPreview, Localizer);
        ApplyContentPreviewCommand?.RaiseCanExecuteChanged();
        RefreshContentPreviewCommand?.RaiseCanExecuteChanged();
        CancelContentPreviewCommand?.RaiseCanExecuteChanged();
    }

    private static string BuildExpressionPreviewText(ChapterContentPreview preview, IAppLocalizer localizer)
    {
        if (!preview.IsValid)
        {
            return string.Join(Environment.NewLine, preview.Errors);
        }

        var projection = ExpressionPreviewProjector.Build(preview);
        return projection.HasChanges ? string.Empty : localizer.GetString("Expression.Preview.NoChanges");
    }

    private void ApplyFrameInfo(bool logResult = true)
    {
        Workspace.ExportPreferences.SetComputationRate(SelectedFrameRateOption.IsValid ? SelectedFrameRateOption.Rate : null);
        if (CurrentInfo is null)
        {
            RefreshRows();
            return;
        }

        var outcome = ClipEditingCoordinator.UpdateFrames(
            CurrentInfo,
            SelectedFrameRateOption,
            EditingOptions.EffectiveFrameDecimalPlaces,
            FrameAccuracyTolerance);
        var result = outcome.FrameResult;
        var detection = outcome.Detection;
        var appliedOption = outcome.AppliedOption;
        appliedFrameRateOption = appliedOption;
        if (detection is not null)
        {
            SelectedFrameRateOption = frameRateService.Options[0];
            SetStatus("Status.DetectedFrameRate", ("displayName", detection.Option.DisplayName), ("confidence", detection.Confidence));
        }
        else if (SelectedFrameRateOption.Code != "Auto")
        {
            SelectedFrameRateOption = result.SelectedOption;
        }

        SetSelectedFrameRateIndexSilent(ComboIndexFor(SelectedFrameRateOption));
        if (logResult)
        {
            var message = $"Frame info updated: option={appliedOption.DisplayName}, fps={result.Rate.ToDecimal():0.###}, round={RoundFrames}, chapters={CurrentInfo.Chapters.Count}";
            if (detection is not null)
            {
                message += $", autoDetected=true, confidence={detection.Confidence}";
            }

            Log(message, "Edit",
                ("option", appliedOption.DisplayName),
                ("fps", $"{result.Rate.ToDecimal():0.###}"),
                ("round", RoundFrames),
                ("chapters", CurrentInfo.Chapters.Count),
                ("autoDetected", detection is not null),
                ("confidence", detection?.Confidence));
        }
        SyncClipOptionsFromSession();
        OnPropertyChanged(nameof(RelatedMediaReferences));
        RefreshRows();
        NotifyStateChanged();
    }

    private async ValueTask ChangeFpsToSelectedOption(CancellationToken cancellationToken = default)
    {
        if (CurrentInfo is null || !SelectedFrameRateOption.IsValid)
        {
            return;
        }

        var sourceFps = ResolveSourceFrameRate();
        var targetOption = SelectedFrameRateOption;
        var targetFps = targetOption.Rate;
        pendingContentPreview = PrepareFrameRateOperation(sourceFps, targetFps);
        SetFrameRateReview(pendingContentPreview, sourceFps, targetFps);
        OnPropertyChanged(nameof(IsContentPreviewPending));
        OnPropertyChanged(nameof(CanPreviewContentOptions));
        OnPropertyChanged(nameof(CanApplyContentPreview));
        ExpressionPreviewText = BuildExpressionPreviewText(pendingContentPreview, Localizer);
        StatusText = Localizer.GetString(pendingContentPreview.IsValid
            ? "Expression.State.Ready"
            : "Expression.State.Invalid");
        ApplyContentPreviewCommand.RaiseCanExecuteChanged();
        CancelContentPreviewCommand.RaiseCanExecuteChanged();
    }

    private FrameRateValue ResolveSourceFrameRate() => CurrentInfo?.FrameRate ?? FrameRateValue.Unknown;

    internal FrameRateValue ComputationFrameRate => SelectedFrameRateOption.IsValid ? SelectedFrameRateOption.Rate : CurrentInfo?.FrameRate ?? FrameRateValue.Unknown;

    /// <summary>
    /// Rebuilds bindable clip options / selection after the workspace session was already updated.
    /// </summary>
    private void ApplyClipSessionUi(ClipSession session, int selectIndex)
    {
        SelectedClipIndex = -1;
        ClipOptions.Clear();
        foreach (var entry in session.ClipOptions)
        {
            ClipOptions.Add(entry);
        }

        if (ClipOptions.Count == 0)
        {
            Workspace.ClearSession();
            return;
        }

        SelectClip(Math.Clamp(selectIndex, 0, ClipOptions.Count - 1), logSelection: false);
    }

    private void SyncClipOptionsFromSession()
    {
        if (Workspace.ClipSession is null)
        {
            return;
        }

        var options = Workspace.ClipSession.ClipOptions;
        for (var i = 0; i < options.Count; i++)
        {
            if (i < ClipOptions.Count)
            {
                if (!ReferenceEquals(ClipOptions[i], options[i]))
                {
                    ClipOptions[i] = options[i];
                }
            }
            else
            {
                ClipOptions.Add(options[i]);
            }
        }

        while (ClipOptions.Count > options.Count)
        {
            ClipOptions.RemoveAt(ClipOptions.Count - 1);
        }
    }

    private void OnClipOptionsChanged(object? sender, NotifyCollectionChangedEventArgs args)
    {
        SyncClipDisplayOptions(args);
        OnPropertyChanged(nameof(IsClipSelectionVisible));
        OnPropertyChanged(nameof(RelatedMediaReferences));
        OnPropertyChanged(nameof(SelectedClipIndex));
        OnPropertyChanged(nameof(SelectedClipDisplayOption));
        NotifyCommandStates();
    }

    private void SyncClipDisplayOptions(NotifyCollectionChangedEventArgs args)
        => displayOptionCoordinator.SyncClipDisplayOptions(args, ClipOptions, ClipDisplayOptions);

    private int ComboIndexFor(FrameRateOption entry)
        => displayOptionCoordinator.ComboIndexFor(entry);

    private FrameRateOption? FrameRateOptionForComboIndex(int frameRateIndex)
        => displayOptionCoordinator.FrameRateOptionForComboIndex(frameRateIndex);
}
