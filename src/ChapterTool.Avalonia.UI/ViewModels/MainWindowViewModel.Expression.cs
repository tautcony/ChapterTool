using System.Globalization;
using ChapterTool.Avalonia.UI.Localization;
using ChapterTool.Avalonia.UI.ViewModels.Tools;
using ChapterTool.Core.Models;
using ChapterTool.Core.Session;
using ChapterTool.Core.Transform;

namespace ChapterTool.Avalonia.UI.ViewModels;

/// <content>Contains expression diagnostics and chapter row behavior for the main window.</content>
public sealed partial class MainWindowViewModel
{
    private void RefreshRows()
    {
        var frameUpdate = CurrentInfo is null ? null : ClipEditingCoordinator.UpdateFrames(CurrentInfo, SelectedFrameRateOption, EditingOptions.EffectiveFrameDecimalPlaces, FrameAccuracyTolerance);
        appliedFrameRateOption = frameUpdate?.AppliedOption;
        var display = frameUpdate?.FrameResult;
        DisplayFrameRate = display?.Rate.ToDecimal() ?? 0m;
        workspaceContentRows.RefreshRows(Rows, display?.Info, EffectiveFrameRateOption, FramePresentationPolicy);
        SetNarrowPreviewLayout(isNarrowPreviewLayout);
        UpdateInlinePreviewProjection();
    }

    private void UpdateInlinePreviewProjection()
    {
        var comparisons = BuildInlinePreviewComparisons(pendingContentPreview);
        foreach (var row in Rows)
        {
            RefreshInlinePreviewRow(row, comparisons);
        }
    }

    private IReadOnlyDictionary<(ChapterTrackId TrackId, ChapterId ChapterId), ExpressionChapterComparison>
        BuildInlinePreviewComparisons(ChapterContentPreview? preview) =>
        preview is { IsValid: true } && Workspace.IsContentTokenCurrent(preview.BaseToken)
            ? ExpressionPreviewProjector.Build(preview, displayFrameRate: EffectiveFrameRateOption.Rate, frameDecimalPlaces: PreviewFrameDecimalPlaces).Chapters.ToDictionary(item => (item.TrackId, item.Id))
            : new Dictionary<(ChapterTrackId TrackId, ChapterId ChapterId), ExpressionChapterComparison>();

    private void RefreshInlinePreviewRow(
        ChapterRowViewModel row,
        IReadOnlyDictionary<(ChapterTrackId TrackId, ChapterId ChapterId), ExpressionChapterComparison> comparisons)
    {
        var comparison = row.TrackId is { } trackId && row.ChapterId is { } chapterId
            && comparisons.TryGetValue((trackId, chapterId), out var mappedComparison)
                ? mappedComparison
                : null;
        row.UpdatePreviewComparison(comparison, DisplayFrameRate, Localizer.GetString("Expression.Value.NotCalculated"));
        UpdatePreviewTimes(row);
        UpdatePreviewValues(row);
        UpdatePreviewAccessibleNames(row);
        UpdatePreviewFramePresentations(row);
    }

    private void UpdatePreviewTimes(ChapterRowViewModel row)
    {
        row.PreviewTimeText = row.HasPreviewTimeChange && row.PreviewComparison?.Candidate is { } candidate
            ? ExpressionChapterRowViewModel.FormatTicks(candidate.StartTicks)
            : string.Empty;
        row.PreviewBeforeTimeText = row.HasPreviewTimeChange && row.PreviewComparison?.Before is { } before
            ? ExpressionChapterRowViewModel.FormatTicks(before.StartTicks)
            : string.Empty;
        row.PreviewTimeDelta = row.PreviewComparison is { } comparison && row.HasPreviewTimeChange
            ? new ExpressionChapterRowViewModel(comparison, showFrames: false, Localizer).DeltaValue
            : string.Empty;
    }

    private void UpdatePreviewValues(ChapterRowViewModel row)
    {
        row.PreviewName = row.HasPreviewNameChange
            ? row.PreviewComparison?.Candidate?.Name ?? Localizer.GetString("Expression.Value.Missing")
            : string.Empty;
        row.PreviewNumber = row.HasPreviewNumberChange
            ? row.PreviewComparison?.Candidate?.DisplayNumber.ToString() ?? Localizer.GetString("Expression.Value.Missing")
            : string.Empty;
        row.PreviewFrames = row.HasChangedFrameText
            ? row.PreviewComparison?.CandidateFrames?.Text ?? Localizer.GetString("Expression.Value.NotCalculated")
            : string.Empty;
        row.PreviewBeforeFrames = row.HasChangedFrameText ? row.PreviewFrameBaseline : string.Empty;
    }

    private void UpdatePreviewAccessibleNames(ChapterRowViewModel row)
    {
        row.PreviewTimeAccessibleName = row.HasPreviewTimeChange
            ? FormatPreviewAccessibleName(Localizer.GetString("Grid.Time"), row.PreviewBeforeTimeText, row.PreviewTimeText, row.PreviewTimeDelta)
            : string.Empty;
        row.PreviewNameAccessibleName = row.HasPreviewNameChange
            ? FormatPreviewAccessibleName(Localizer.GetString("Grid.Name"), row.Name, row.PreviewName)
            : string.Empty;
        row.PreviewNumberAccessibleName = row.HasPreviewNumberChange
            ? FormatPreviewAccessibleName(Localizer.GetString("Grid.Number"), row.Number.ToString(CultureInfo.CurrentCulture), row.PreviewNumber)
            : string.Empty;
        row.PreviewFramesAccessibleName = row.HasPreviewFramesChange
            ? FormatPreviewAccessibleName(Localizer.GetString("Grid.Frames"), row.PreviewBeforeFrames, row.PreviewFrames)
            : string.Empty;
    }

    private void UpdatePreviewFramePresentations(ChapterRowViewModel row)
    {
        var compareFrames = row.HasChangedFrameText ||
            (row.PreviewComparison is { Before: { } original, Candidate: { } updated } && original.StartTicks != updated.StartTicks);
        var beforeInput = compareFrames && row.PreviewComparison is { Before: { } before, BeforeFrames: { } beforeFrames }
            ? CreateFramePresentationInput(before.StartTicks, beforeFrames.FrameRate, row.PreviewBeforeFrames)
            : null;
        var candidateInput = compareFrames && row.PreviewComparison is { Candidate: { } candidate, CandidateFrames: { } candidateFrames }
            ? CreateFramePresentationInput(candidate.StartTicks, candidateFrames.FrameRate, row.PreviewFrames)
            : null;
        row.SetPreviewFramePresentationInputs(beforeInput, candidateInput, FramePresentationPolicy);
        if (!row.HasPreviewFramesChange)
        {
            return;
        }

        var beforeDescription = row.PreviewBeforeFramePresentation?.AccessibleDescription ?? row.PreviewBeforeFrames;
        var candidateDescription = row.PreviewCandidateFramePresentation?.AccessibleDescription ?? row.PreviewFrames;
        row.PreviewFramesAccessibleName = FormatPreviewAccessibleName(
            Localizer.GetString("Grid.Frames"),
            $"{Localizer.GetString("Expression.Preview.BeforeFrames")}: {beforeDescription}",
            $"{Localizer.GetString("Expression.Preview.CandidateFrames")}: {candidateDescription}");
    }

    private FramePresentationInput CreateFramePresentationInput(long startTicks, FrameRateValue rate, string fallback)
    {
        if (SelectedFrameRateOption.IsValid && SelectedFrameRateOption.Rate.IsKnown)
        {
            return new FramePresentationInput(startTicks, SelectedFrameRateOption.Rate, fallback);
        }

        if (rate.IsKnown)
        {
            return new FramePresentationInput(startTicks, rate, fallback);
        }

        return EffectiveFrameRateOption.Rate.IsKnown
            ? new FramePresentationInput(startTicks, EffectiveFrameRateOption.Rate, fallback)
            : FramePresentationInput.FromNumericText(fallback);
    }

    internal FramePresentationPolicy FramePresentationPolicy => new(
        RoundFrames,
        ShowRepeatingFrameDecimals && EditingOptions.FrameDisplay == Core.Editing.FrameDisplayMode.FullPrecision,
        PreviewFrameDecimalPlaces);

    internal void RefreshFramePresentations()
    {
        var policy = FramePresentationPolicy;
        foreach (var row in Rows)
        {
            row.RefreshFramePresentation(policy);
        }
    }

    private string FormatPreviewAccessibleName(string field, string before, string candidate, string delta = "") =>
        Localizer.Format(LocalizedMessage.Create(
            "Expression.Preview.ComparisonAccessibleName",
            ("field", field),
            ("before", before),
            ("candidate", candidate),
            ("delta", delta)));

    internal void SetNarrowPreviewLayout(bool isNarrow)
    {
        isNarrowPreviewLayout = isNarrow;
        foreach (var row in Rows)
        {
            row.IsNarrowPreviewLayout = isNarrow;
        }
    }

    internal decimal DisplayFrameRate { get; private set; }

    public FrameRateValue ExpressionFrameRate => ComputationFrameRate;

    internal FrameRateOption SelectedFrameRateOption { get; private set; }

    internal FrameRateOption EffectiveFrameRateOption => appliedFrameRateOption ?? SelectedFrameRateOption;

    private int PreviewFrameDecimalPlaces => EditingOptions.EffectiveFrameDecimalPlaces;

    internal void RefreshRowsFromPort() => RefreshRows();

}
