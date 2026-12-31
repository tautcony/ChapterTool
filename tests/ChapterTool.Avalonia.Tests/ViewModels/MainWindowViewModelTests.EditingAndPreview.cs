using System.ComponentModel;
using ChapterTool.Avalonia.Services;
using ChapterTool.Avalonia.UI.Localization;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Avalonia.UI.ViewModels;
using ChapterTool.Contracts.Configuration;
using ChapterTool.Contracts.PlatformPorts;
using ChapterTool.Core.Diagnostics;
using ChapterTool.Core.Editing;
using ChapterTool.Core.Exporting;
using ChapterTool.Core.Importing;
using ChapterTool.Core.Models;
using ChapterTool.Core.Session;
using ChapterTool.Core.Transform;
using ChapterTool.Core.Transform.Expressions.Lua;
using ChapterTool.Infrastructure.Platform;
using ChapterTool.TestSupport;
using Microsoft.Extensions.Logging;

namespace ChapterTool.Avalonia.Tests.ViewModels;

public sealed partial class MainWindowViewModelTests
{
    [Fact]
    public async Task BoundOptionsDriveSaveAndPreviewWithoutControlScrape()
    {
        var save = new FakeSaveService();
        var vm = CreateViewModel(saveService: save);
        await vm.LoadCommand.ExecuteAsync("movie.txt");

        // Authoritative bindable state only — no ReadAdvancedOptions-style scrape.
        vm.SourcePath = "movie.txt";
        vm.SaveFormatIndex = ChapterExportFormats.IndexOf(ChapterExportFormat.Xml);
        vm.XmlLanguage = "eng";
        vm.ChapterNameModeIndex = 0;
        vm.OrderShift = 5;
        vm.Expression = "t + 2";
        vm.RoundFrames = true;

        await vm.PreviewContentOptionsCommand.ExecuteAsync();
        Assert.Equal("00:00:00.000", vm.Rows[0].TimeText);
        Assert.True(vm.IsContentPreviewPending);
        await vm.ApplyContentPreviewCommand.ExecuteAsync();

        var preview = vm.BuildPreview();
        await vm.SaveCommand.ExecuteAsync("out");

        Assert.Equal("movie.txt", vm.SourcePath);
        Assert.Equal(ChapterExportFormat.Xml, vm.SaveFormat);
        Assert.Contains("ChapterTimeStart", preview, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(save.LastOptions);
        Assert.Equal(ChapterExportFormat.Xml, save.LastOptions.Format);
        Assert.Equal("eng", save.LastOptions.XmlLanguage);
        Assert.Equal(TimeSpan.Zero, save.LastInfo!.Chapters[0].StartTime);
    }

    [Theory]
    [InlineData(ChapterGridColumnIds.Time)]
    [InlineData(ChapterGridColumnIds.Name)]
    [InlineData(ChapterGridColumnIds.Frames)]
    public async Task StableColumnIdentityRoutesCellEdits(string columnId)
    {
        var vm = CreateViewModel();
        await vm.LoadCommand.ExecuteAsync("movie.txt");

        switch (columnId)
        {
            case ChapterGridColumnIds.Time:
                await vm.EditTimeCommand.ExecuteAsync(new ChapterCellEdit(0, "0:0:5.000"));
                Assert.Equal("00:00:05.000", vm.Rows[0].TimeText);
                Assert.Equal("120", vm.Rows[0].FramesInfo);
                break;
            case ChapterGridColumnIds.Name:
                await vm.EditNameCommand.ExecuteAsync(new ChapterCellEdit(0, "Renamed"));
                Assert.Equal("Renamed", vm.Rows[0].Name);
                break;
            case ChapterGridColumnIds.Frames:
                await vm.EditFrameCommand.ExecuteAsync(new ChapterCellEdit(0, "120"));
                Assert.Equal("120", vm.Rows[0].FramesInfo);
                break;
            default:
                Assert.Fail($"Unexpected column id '{columnId}'.");
                break;
        }
    }

    [Fact]
    public async Task Rejected_time_edit_restores_the_committed_row_value()
    {
        var vm = CreateViewModel();
        await vm.LoadCommand.ExecuteAsync("movie.txt");

        await vm.EditTimeCommand.ExecuteAsync(new ChapterCellEdit(0, "25:00:00.000"));

        Assert.Equal("00:00:00.000", vm.Rows[0].TimeText);
        Assert.Contains("24 hours", vm.StatusText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SaveProjectsChaptersAndDelegatesNeutralOptions()
    {
        var save = new FakeSaveService();
        var vm = CreateViewModel(saveService: save);
        await vm.LoadCommand.ExecuteAsync("movie.txt");
        vm.SaveFormat = ChapterExportFormat.Cue;
        vm.XmlLanguage = "jpn";
        vm.AutoGenerateNames = true;
        vm.OrderShift = 2;
        vm.Expression = "t + 1";

        await vm.PreviewContentOptionsCommand.ExecuteAsync();
        Assert.Equal("00:00:00.000", vm.Rows[0].TimeText);
        await vm.ApplyContentPreviewCommand.ExecuteAsync();

        await vm.SaveCommand.ExecuteAsync("out");

        Assert.NotNull(save.LastOptions);
        Assert.Equal(ChapterExportFormat.Cue, save.LastOptions.Format);
        Assert.Equal("jpn", save.LastOptions.XmlLanguage);
        Assert.NotNull(save.LastInfo);
        Assert.Equal(3, save.LastInfo.Chapters[0].DisplayNumber);
        Assert.Equal("Chapter 01", save.LastInfo.Chapters[0].Name);
        Assert.Equal(TimeSpan.Zero, save.LastInfo.Chapters[0].StartTime);
        Assert.Equal(Path.GetFullPath("out"), save.LastDirectory);
    }

    [Fact]
    public async Task ExpressionPreviewIsReadOnlyUntilAppliedAndExportUsesCommittedValues()
    {
        var save = new FakeSaveService();
        var vm = CreateViewModel(saveService: save);
        await vm.LoadCommand.ExecuteAsync("movie.txt");
        vm.SaveFormat = ChapterExportFormat.Txt;

        vm.Expression = "t + 1";
        vm.AutoGenerateNames = true;
        vm.OrderShift = 2;

        vm.RefreshExpressionPreviewNow();
        Assert.True(vm.CanApplyContentPreview);
        Assert.Equal("00:00:00.000", vm.Rows[0].TimeText);
        Assert.Equal(1, vm.Rows[0].Number);
        Assert.Equal("00:00:01.000", vm.Rows[0].PreviewTimeText);
        Assert.Empty(vm.ExpressionPreviewText);
        await vm.CancelContentPreviewCommand.ExecuteAsync();
        Assert.Equal("00:00:00.000", vm.Rows[0].TimeText);

        vm.RefreshExpressionPreviewNow();
        await vm.ApplyContentPreviewCommand.ExecuteAsync();
        vm.ExpressionSourceName = "inline";

        Assert.Equal("00:00:01.000", vm.Rows[0].TimeText);
        Assert.Equal("24", vm.Rows[0].FramesInfo);
        Assert.True(vm.Rows[0].IsFrameAccurate);
        Assert.Contains("CHAPTER03=00:00:01.000", vm.BuildPreview(), StringComparison.Ordinal);
        Assert.True(vm.AutoGenerateNames);
        Assert.Equal(2, vm.OrderShift);

        await vm.SaveCommand.ExecuteAsync("out");

        Assert.NotNull(save.LastInfo);
        Assert.Equal(TimeSpan.FromSeconds(1), save.LastInfo.Chapters[0].StartTime);
        Assert.Equal("24", save.LastInfo.Chapters[0].FramesInfo);
        Assert.Equal(FrameAccuracy.Accurate, save.LastInfo.Chapters[0].FrameAccuracy);
        Assert.NotNull(save.LastOptions);
    }

    [Fact]
    public async Task MainExpressionPreviewCombinesPendingNamesAndOrderInOneCandidate()
    {
        var vm = CreateViewModel();
        await vm.LoadCommand.ExecuteAsync("movie.txt");
        vm.UseTemplateNames = true;
        vm.ChapterNameTemplateText = "Opening\nFinale";
        vm.OrderShift = 2;
        vm.Expression = "t + 1";

        vm.RefreshExpressionPreviewNow();

        Assert.Equal("00:00:00.000", vm.Rows[0].TimeText);
        Assert.Equal("Intro", vm.Rows[0].Name);
        Assert.Equal("00:00:01.000", vm.Rows[0].PreviewTimeText);
        Assert.Equal("Opening", vm.Rows[0].PreviewName);
        Assert.Equal("3", vm.Rows[0].PreviewNumber);
        Assert.True(vm.CanApplyContentPreview);

        await vm.ApplyContentPreviewCommand.ExecuteAsync();

        Assert.Equal("00:00:01.000", vm.Rows[0].TimeText);
        Assert.Equal("Opening", vm.Rows[0].Name);
        Assert.Equal(3, vm.Rows[0].Number);
    }

    [Fact]
    public async Task Candidate_projection_keeps_committed_rows_and_content_history_unchanged()
    {
        var save = new FakeSaveService();
        var vm = CreateViewModel(saveService: save);
        await vm.LoadCommand.ExecuteAsync("movie.txt");
        vm.SaveFormat = ChapterExportFormat.Txt;

        var row = Assert.Single(vm.Rows);
        var trackId = row.TrackId;
        var chapterId = row.ChapterId;
        var originalTime = row.TimeText;
        var originalNumber = row.Number;
        var originalName = row.Name;
        var originalFrames = row.FramesInfo;
        var mutationRevision = vm.Workspace.ContentSession!.Snapshot.MutationRevision;
        Assert.False(row.HasPreviewTimeChange);
        Assert.False(row.HasPreviewNameChange);
        Assert.False(row.HasPreviewNumberChange);
        Assert.False(row.HasPreviewFramesChange);

        vm.Expression = "t + 1";
        vm.RefreshExpressionPreviewNow();

        Assert.True(vm.CanApplyContentPreview);
        Assert.Same(row, vm.Rows[0]);
        Assert.Equal(trackId, row.TrackId);
        Assert.Equal(chapterId, row.ChapterId);
        Assert.Equal(originalTime, row.TimeText);
        Assert.Equal(originalNumber, row.Number);
        Assert.Equal(originalName, row.Name);
        Assert.Equal(originalFrames, row.FramesInfo);
        Assert.True(row.HasPreviewTimeChange);
        Assert.Equal("00:00:00.000", row.PreviewBeforeTimeText);
        Assert.Equal("00:00:01.000", row.PreviewTimeText);
        Assert.Equal("+00:00:01.000", row.PreviewTimeDelta);
        Assert.False(row.HasPreviewNameChange);
        Assert.False(row.HasPreviewNumberChange);
        Assert.True(row.HasPreviewFramesChange);
        Assert.Equal("24", row.PreviewFrames);
        Assert.Equal(mutationRevision, vm.Workspace.ContentSession.Snapshot.MutationRevision);

        await vm.SaveCommand.ExecuteAsync("out");

        Assert.NotNull(save.LastInfo);
        Assert.Equal(TimeSpan.Zero, save.LastInfo.Chapters[0].StartTime);
        Assert.Equal(originalName, save.LastInfo.Chapters[0].Name);
    }

    [Fact]
    public async Task Inline_time_preview_is_hidden_when_values_match_at_millisecond_precision()
    {
        var start = TimeSpan.FromTicks(1_000);
        var info = new ChapterSet("movie.txt", "movie.txt", ChapterImportFormat.Ogm, FrameRateValue.Approximate(24m),
            TimeSpan.FromSeconds(1), [new Chapter(1, start, "Submillisecond")]);
        var vm = CreateViewModel(new FakeLoadService(ImportResult("movie.txt", info)));
        await vm.LoadCommand.ExecuteAsync("movie.txt");
        var row = Assert.Single(vm.Rows);

        vm.Expression = "t + 0.0001";
        vm.RefreshExpressionPreviewNow();

        Assert.Equal("00:00:00.000", row.TimeText);
        Assert.False(row.HasPreviewTimeChange);
        Assert.Empty(row.PreviewBeforeTimeText);
        Assert.Empty(row.PreviewTimeText);
        Assert.Empty(row.PreviewTimeDelta);
        Assert.False(row.HasPreviewFramesChange);
    }

    [Fact]
    public async Task Inline_time_preview_uses_fixed_millisecond_precision()
    {
        var start = TimeSpan.FromTicks(1_000);
        var info = new ChapterSet("movie.txt", "movie.txt", ChapterImportFormat.Ogm, FrameRateValue.Approximate(24m),
            TimeSpan.FromSeconds(1), [new Chapter(1, start, "Submillisecond")]);
        var vm = CreateViewModel(new FakeLoadService(ImportResult("movie.txt", info)));
        await vm.LoadCommand.ExecuteAsync("movie.txt");
        var row = Assert.Single(vm.Rows);

        vm.Expression = "t + 0.0006";
        vm.RefreshExpressionPreviewNow();

        Assert.Equal("00:00:00.000", row.PreviewBeforeTimeText);
        Assert.Equal("00:00:00.001", row.PreviewTimeText);
        Assert.Equal("+00:00:00.001", row.PreviewTimeDelta);
    }

    [Fact]
    public async Task Inline_frame_preview_preserves_unrounded_display_when_rounding_is_disabled()
    {
        var info = new ChapterSet("movie.txt", "movie.txt", ChapterImportFormat.Ogm, FrameRateValue.Approximate(24m),
            TimeSpan.FromSeconds(1), [new Chapter(1, TimeSpan.Zero, "Intro")]);
        var vm = CreateViewModel(new FakeLoadService(ImportResult("movie.txt", info)));
        await vm.LoadCommand.ExecuteAsync("movie.txt");
        vm.SetFrameOptions(frameRateIndex: 3, roundFrames: false);

        vm.Expression = "t + 0.0004";
        vm.RefreshExpressionPreviewNow();

        var row = Assert.Single(vm.Rows);
        Assert.True(row.HasPreviewFramesChange);
        Assert.Equal("0.0", row.PreviewBeforeFrames);
        Assert.Equal("0", row.PreviewBeforeFramePresentation?.PlainNumericText);
        Assert.Equal("0.01", row.PreviewFrames);
    }


    [Fact]
    public async Task ExpressionDraftDoesNotRunDuringOptionPreviewOrExport()
    {
        var save = new FakeSaveService();
        var vm = CreateViewModel(saveService: save);
        await vm.LoadCommand.ExecuteAsync("movie.txt");
        vm.SaveFormat = ChapterExportFormat.Txt;
        vm.Expression = "t + 2";
        vm.AutoGenerateNames = true;
        vm.OrderShift = 3;

        await vm.PreviewContentOptionsCommand.ExecuteAsync();
        Assert.Equal(1, vm.Rows[0].Number);
        await vm.ApplyContentPreviewCommand.ExecuteAsync();

        var preview = vm.BuildPreview();
        await vm.SaveCommand.ExecuteAsync("out");

        Assert.Contains("CHAPTER04=00:00:00.000", preview, StringComparison.Ordinal);
        Assert.Contains("CHAPTER04NAME=Chapter 01", preview, StringComparison.Ordinal);
        Assert.NotNull(save.LastInfo);
        Assert.Equal(4, save.LastInfo.Chapters[0].DisplayNumber);
        Assert.Equal("Chapter 01", save.LastInfo.Chapters[0].Name);
        Assert.Equal(TimeSpan.Zero, save.LastInfo.Chapters[0].StartTime);
    }

    [Fact]
    public async Task StaleExpressionCandidateRefreshesFromCurrentDocumentBeforeApply()
    {
        var vm = CreateViewModel();
        await vm.LoadCommand.ExecuteAsync("movie.txt");
        vm.Expression = "t + 1";
        vm.RefreshExpressionPreviewNow();

        var session = Assert.IsType<SessionState>(vm.Workspace.ContentSession);
        var snapshot = session.Snapshot;
        var track = snapshot.Document.Tracks[0];
        var candidateTrack = new EditableChapterTrack(
            track.Id,
            track.Name,
            track.Chapters.SetItem(0, track.Chapters[0] with { StartTicks = TimeSpan.FromSeconds(10).Ticks }),
            track.Segments);
        var candidateDocument = new EditableChapterDocument(
            snapshot.Document.Id,
            snapshot.Document.Title,
            snapshot.Document.SourceName,
            snapshot.Document.ImportFormat,
            snapshot.Document.Duration,
            snapshot.Document.Tracks.SetItem(0, candidateTrack));
        var externalOutcome = await session.ExecuteAsync(
            snapshot.BaseToken,
            Guid.NewGuid(),
            "external-time-change",
            (_, _) => ValueTask.FromResult(candidateDocument),
            operationDescription: "External edit");
        Assert.Equal(TransactionOutcomeKind.Committed, externalOutcome.Kind);
        vm.Workspace.PublishContentDocument(externalOutcome.Snapshot.Document);
        vm.RefreshRowsFromPort();

        Assert.Equal("00:00:10.000", vm.Rows[0].TimeText);
        Assert.False(vm.Rows[0].HasPreviewTimeChange);
        Assert.Contains("out of date", vm.ExpressionPreviewText, StringComparison.Ordinal);
        Assert.False(vm.CanApplyContentPreview);
        Assert.True(vm.CanRefreshContentPreview);
        await vm.RefreshContentPreviewCommand.ExecuteAsync();

        Assert.Equal("00:00:10.000", vm.Rows[0].TimeText);
        Assert.True(vm.CanApplyContentPreview);
        Assert.Equal("00:00:10.000", vm.Rows[0].PreviewBeforeTimeText);
        Assert.Equal("00:00:11.000", vm.Rows[0].PreviewTimeText);
        await vm.ApplyContentPreviewCommand.ExecuteAsync();

        Assert.Equal("00:00:11.000", vm.Rows[0].TimeText);
    }

    [Fact]
    public async Task StaleChapterOptionsPreviewRequiresRefreshBeforeApply()
    {
        var vm = CreateViewModel();
        await vm.LoadCommand.ExecuteAsync("movie.txt");
        vm.OrderShift = 2;
        await vm.PreviewContentOptionsCommand.ExecuteAsync();

        var session = Assert.IsType<SessionState>(vm.Workspace.ContentSession);
        var snapshot = session.Snapshot;
        var externalOutcome = await session.ExecuteAsync(
            snapshot.BaseToken,
            Guid.NewGuid(),
            "external-title-change",
            (document, _) => ValueTask.FromResult(new EditableChapterDocument(
                document.Id,
                "External title",
                document.SourceName,
                document.ImportFormat,
                document.Duration,
                document.Tracks)),
            operationDescription: "External edit");
        Assert.Equal(TransactionOutcomeKind.Committed, externalOutcome.Kind);

        Assert.False(vm.CanApplyContentPreview);
        Assert.True(vm.CanRefreshContentPreview);
        await vm.RefreshContentPreviewCommand.ExecuteAsync();

        Assert.True(vm.CanApplyContentPreview);
        Assert.False(vm.CanRefreshContentPreview);
        Assert.Empty(vm.ContentPreviewMetadataTooltip);
        await vm.ApplyContentPreviewCommand.ExecuteAsync();

        Assert.Equal(3, vm.Rows[0].Number);
        Assert.Equal("External title", vm.Workspace.ContentSession!.Snapshot.Document.Title);
    }

    [Fact]
    public async Task NamingAndOrderOptionsApplyToRowsAndPreview()
    {
        var vm = CreateViewModel();
        await vm.LoadCommand.ExecuteAsync("movie.txt");
        vm.SaveFormat = ChapterExportFormat.Txt;

        vm.OrderShift = 2;
        vm.AutoGenerateNames = true;

        await vm.PreviewContentOptionsCommand.ExecuteAsync();
        Assert.Equal(1, vm.Rows[0].Number);
        await vm.ApplyContentPreviewCommand.ExecuteAsync();

        Assert.Equal(3, vm.Rows[0].Number);
        Assert.Equal("Chapter 01", vm.Rows[0].Name);
        Assert.Contains("CHAPTER03=00:00:00.000", vm.BuildPreview(), StringComparison.Ordinal);
        Assert.Contains("CHAPTER03NAME=Chapter 01", vm.BuildPreview(), StringComparison.Ordinal);

        vm.AutoGenerateNames = false;
        vm.UseTemplateNames = true;

        Assert.Equal("Chapter 01", vm.Rows[0].Name);

        vm.ChapterNameTemplateText = "Opening";

        await vm.PreviewContentOptionsCommand.ExecuteAsync();
        await vm.ApplyContentPreviewCommand.ExecuteAsync();

        Assert.Equal("Opening", vm.Rows[0].Name);
        Assert.Contains("CHAPTER03NAME=Opening", vm.BuildPreview(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task NegativeOrderShiftNormalizesToZeroAcrossRowsPreviewAndSave()
    {
        var save = new FakeSaveService();
        var vm = CreateViewModel(saveService: save);
        await vm.LoadCommand.ExecuteAsync("movie.txt");
        vm.SaveFormat = ChapterExportFormat.Txt;

        vm.OrderShift = -2;

        Assert.Equal(1, vm.Rows[0].Number);
        var preview = vm.BuildPreview();
        Assert.Contains("CHAPTER01=00:00:00.000", preview, StringComparison.Ordinal);
        Assert.DoesNotContain("CHAPTER00", preview, StringComparison.Ordinal);
        Assert.DoesNotContain("CHAPTER-01", preview, StringComparison.Ordinal);

        await vm.SaveCommand.ExecuteAsync("out");

        Assert.NotNull(save.LastInfo);
        Assert.Equal(1, save.LastInfo.Chapters[0].DisplayNumber);
        Assert.NotNull(save.LastOptions);
    }

    [Fact]
    public async Task OrderShiftUsesOutputChapterOrderAndSkipsSeparators()
    {
        var load = new FakeLoadService(ImportResult(
            "album.cue",
            Info(
                ChapterImportFormat.Cue,
                "album.cue",
                new Chapter(1, TimeSpan.Zero, "A", "0"),
                Chapter.Separator(),
                new Chapter(2, TimeSpan.FromSeconds(7), "B", "168"))));
        var vm = CreateViewModel(load);
        await vm.LoadCommand.ExecuteAsync("album.cue");
        vm.SaveFormat = ChapterExportFormat.Txt;

        vm.OrderShift = 2;

        await vm.PreviewContentOptionsCommand.ExecuteAsync();
        await vm.ApplyContentPreviewCommand.ExecuteAsync();

        Assert.Equal([3, 0, 4], vm.Rows.Select(static row => row.Number).ToArray());
        var preview = vm.BuildPreview();
        Assert.Contains("CHAPTER03=00:00:00.000", preview, StringComparison.Ordinal);
        Assert.Contains("CHAPTER04=00:00:07.000", preview, StringComparison.Ordinal);
        Assert.DoesNotContain("CHAPTER-01", preview, StringComparison.Ordinal);
        Assert.DoesNotContain("CHAPTER05", preview, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OrderShiftImmediatelyPreviewsRenumberedChaptersBeforeApplying()
    {
        var load = new FakeLoadService(ImportResult(
            "movie.txt",
            Info(ChapterImportFormat.Ogm, "movie.txt",
                new Chapter(1, TimeSpan.Zero, "A"),
                new Chapter(2, TimeSpan.FromSeconds(1), "B"))));
        var vm = CreateViewModel(load);
        await vm.LoadCommand.ExecuteAsync("movie.txt");

        vm.OrderShift = 2;

        Assert.True(vm.IsContentPreviewPending);
        Assert.True(vm.CanApplyContentPreview);
        Assert.Equal([1, 2], vm.Rows.Select(static row => row.Number).ToArray());
        Assert.Equal(["3", "4"], vm.Rows.Select(static row => row.PreviewNumber).ToArray());

        await vm.ApplyContentPreviewCommand.ExecuteAsync();

        Assert.Equal([3, 4], vm.Rows.Select(static row => row.Number).ToArray());
    }

    [Fact]
    public async Task ZeroOrderShiftUsesFirstChapterNumber()
    {
        var vm = CreateViewModel();
        await vm.LoadCommand.ExecuteAsync("movie.txt");
        vm.SaveFormat = ChapterExportFormat.Txt;

        vm.OrderShift = 0;

        Assert.Equal(1, vm.Rows[0].Number);
        Assert.Contains("CHAPTER01=00:00:00.000", vm.BuildPreview(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task NegativeExpressionResultIsRejectedWithoutChangingRowsOrSavedInfo()
    {
        var save = new FakeSaveService();
        var load = new FakeLoadService(ImportResult("movie.txt", Info(ChapterImportFormat.Ogm, "movie.txt", new Chapter(1, TimeSpan.FromSeconds(10), "Intro", "240"))));
        var vm = CreateViewModel(load, save);
        await vm.LoadCommand.ExecuteAsync("movie.txt");

        vm.Expression = "t - 10000";

        vm.RefreshExpressionPreviewNow();
        Assert.False(vm.CanApplyContentPreview);
        Assert.Equal("00:00:10.000", vm.Rows[0].TimeText);
        await vm.CancelContentPreviewCommand.ExecuteAsync();

        Assert.Equal("00:00:10.000", vm.Rows[0].TimeText);
        Assert.Equal("240", vm.Rows[0].FramesInfo);
        Assert.True(vm.Rows[0].IsFrameAccurate);

        await vm.SaveCommand.ExecuteAsync("out");

        Assert.NotNull(save.LastInfo);
        Assert.Equal(TimeSpan.FromSeconds(10), save.LastInfo.Chapters[0].StartTime);
        Assert.Equal("240", save.LastInfo.Chapters[0].FramesInfo);
        Assert.Equal(FrameAccuracy.Neutral, save.LastInfo.Chapters[0].FrameAccuracy);
    }
}
