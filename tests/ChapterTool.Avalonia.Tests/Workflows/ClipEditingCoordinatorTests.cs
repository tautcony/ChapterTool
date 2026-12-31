using ChapterTool.Avalonia.UI.ViewModels;
using ChapterTool.Avalonia.UI.Workflows;
using ChapterTool.Core.Editing;
using ChapterTool.Core.Models;
using ChapterTool.Core.Session;
using ChapterTool.Core.Transform;

namespace ChapterTool.Avalonia.Tests.Workflows;

public sealed class ClipEditingCoordinatorTests
{
    [Fact]
    public async Task Operations_without_active_session_guard_safely()
    {
        var workspace = new ChapterWorkspace();
        var coordinator = CreateCoordinator(workspace);

        Assert.Null(coordinator.CurrentChapterSet);
        Assert.False(coordinator.SelectClip(0));
        Assert.Null(await coordinator.UndoContentAsync());
        Assert.Null(await coordinator.RedoContentAsync());
        Assert.Throws<InvalidOperationException>(() =>
            coordinator.PrepareCandidate("No session", focused => new ChapterCandidateBuildResult(true, focused, [], [])));
    }

    [Fact]
    public async Task Execute_undo_redo_and_select_clip_publish_workspace_state()
    {
        var workspace = CreateLoadedWorkspace();
        var coordinator = CreateCoordinator(workspace);

        Assert.False(coordinator.SelectClip(-1));
        Assert.False(coordinator.SelectClip(5));
        Assert.True(coordinator.SelectClip(1));
        Assert.Equal("C", coordinator.CurrentChapterSet?.Chapters[0].Name);

        var applied = await coordinator.ExecuteCandidateAsync("Rename", focused =>
        {
            var track = focused.Tracks[0];
            var first = track.Chapters[0];
            var updatedTrack = new EditableChapterTrack(track.Id, track.Name, track.Chapters.SetItem(0, first with { Name = "Edited C" }),
                track.Segments, track.FrameRate);
            var updatedDoc = new EditableChapterDocument(focused.Id, focused.Title, focused.SourceName, focused.ImportFormat,
                focused.Duration, [updatedTrack]);
            return new ChapterCandidateBuildResult(true, updatedDoc, [first.Id], []);
        });
        Assert.Equal(TransactionOutcomeKind.Committed, applied.Kind);
        Assert.Equal("Edited C", coordinator.CurrentChapterSet?.Chapters[0].Name);

        var undone = await coordinator.UndoContentAsync();
        Assert.Equal(HistoryNavigationOutcomeKind.Committed, undone?.Kind);
        Assert.Equal("C", coordinator.CurrentChapterSet?.Chapters[0].Name);

        var redone = await coordinator.RedoContentAsync();
        Assert.Equal(HistoryNavigationOutcomeKind.Committed, redone?.Kind);
        Assert.Equal("Edited C", coordinator.CurrentChapterSet?.Chapters[0].Name);
    }

    [Fact]
    public async Task Edit_missing_chapter_returns_invalid_preview()
    {
        var workspace = CreateLoadedWorkspace();
        var coordinator = CreateCoordinator(workspace);

        var preview = coordinator.Edit(new ChapterCellEdit(99, "X"), ChapterEditKind.Name, FrameRateValue.Rational(24000, 1001));
        var outcome = await ChapterContentOperationSession.ApplyAsync(workspace.ContentSession!, preview);

        Assert.Equal(TransactionOutcomeKind.Invalid, outcome.Kind);
        Assert.Contains("no longer exists", outcome.Errors[0], StringComparison.OrdinalIgnoreCase);
    }

    private static ClipEditingCoordinator CreateCoordinator(ChapterWorkspace workspace) =>
        new(workspace, new ChapterEditingService(new ChapterTimeFormatter()), new FrameRateService());

    private static ChapterWorkspace CreateLoadedWorkspace()
    {
        var workspace = new ChapterWorkspace();
        var revision = workspace.BeginLoadOperation();
        var group = new ChapterImportSource(
            "movie.mpls",
            [
                new ChapterImportEntry(
                    "clip-0",
                    "00001",
                    new ChapterSet("00001", "00001", ChapterImportFormat.Mpls, FrameRateValue.Rational(24000, 1001), TimeSpan.FromSeconds(10),
                        [new Chapter(1, TimeSpan.Zero, "A")])),
                new ChapterImportEntry(
                    "clip-1",
                    "00002",
                    new ChapterSet("00002", "00002", ChapterImportFormat.Mpls, FrameRateValue.Rational(24000, 1001), TimeSpan.FromSeconds(10),
                        [new Chapter(1, TimeSpan.Zero, "C")]))
            ]);
        Assert.True(workspace.TryCommitLoad(revision, new LocalPathChapterSource("movie.mpls"),
            ClipSessionTransitions.FromLoad(group), EditableChapterDocumentAdapter.FromChapterImportSource(group)));
        return workspace;
    }
}
