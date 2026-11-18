using ChapterTool.Avalonia.Services;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Avalonia.UI.Workflows;
using ChapterTool.Core.Diagnostics;
using ChapterTool.Core.Editing;
using ChapterTool.Core.Exporting;
using ChapterTool.Core.Importing;
using ChapterTool.Core.Models;
using ChapterTool.Core.Session;
using ChapterTool.Core.Transform;

namespace ChapterTool.Avalonia.Tests.Workflows;

public sealed class ChapterSourceLoaderContractTests
{
    [Fact]
    public async Task DesktopTextDocumentReaderReturnsBytesAndRejectsOversizedFiles()
    {
        var directory = Path.Combine(Path.GetTempPath(), "ChapterTool.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var validPath = Path.Combine(directory, "names.txt");
        var oversizedPath = Path.Combine(directory, "large.txt");

        try
        {
            await File.WriteAllBytesAsync(validPath, [0xEF, 0xBB, 0xBF, .. "Opening"u8.ToArray()]);
            var selected = await DesktopTextDocumentReader.ReadAsync(validPath, TestContext.Current.CancellationToken);
            Assert.Equal("names.txt", selected.FileName);
            Assert.Equal("Opening", ChapterTextDocumentReader.Decode(selected));

            await using (var stream = File.Create(oversizedPath))
            {
                stream.SetLength(ChapterTool.Core.Boundaries.PortableInputPolicy.MaxBytes + 1);
            }

            await Assert.ThrowsAsync<InvalidDataException>(async () =>
                await DesktopTextDocumentReader.ReadAsync(oversizedPath, TestContext.Current.CancellationToken));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task WorkflowPassesBufferedSourcesToTheRequiredLoader()
    {
        var source = new BufferedChapterSource("movie.txt", [1, 2, 3]);
        var loader = new CapturingSourceLoader(CreateImportResult());
        var workspace = new ChapterWorkspace();
        var workflow = new LoadSaveWorkflow(workspace, new NoOpSaveService(), loader);

        var result = await workflow.LoadAsync(source, _ => { }, TestContext.Current.CancellationToken);

        Assert.Equal(LoadWorkflowState.Succeeded, result.State);
        Assert.Same(source, loader.LoadedSource);
        Assert.Same(source, workspace.CurrentSource);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedOrCancelledReplacementPreservesTheRetainedSession(bool cancelReplacement)
    {
        var originalSource = new BufferedChapterSource("original.mpls", [1]);
        var replacementSource = new BufferedChapterSource("replacement.mpls", [2]);
        var loader = new QueuedSourceLoader(
            CreateImportResult(ChapterImportFormat.Mpls, entryCount: 2),
            cancelReplacement
                ? CreateImportResult()
                : ChapterImportResult.Failed(new ChapterDiagnostic(
                    DiagnosticSeverity.Error, ChapterDiagnosticCode.InvalidStructure, "failed")),
            CreateImportResult(ChapterImportFormat.Mpls, entryCount: 2));
        var workspace = new ChapterWorkspace();
        var workflow = new LoadSaveWorkflow(workspace, new NoOpSaveService(), loader);

        var loaded = await workflow.LoadAsync(originalSource, _ => { }, TestContext.Current.CancellationToken);
        Assert.Equal(LoadWorkflowState.Succeeded, loaded.State);
        workspace.SelectClip(1);
        var expectedSession = workspace.ClipSession;
        var expectedSnapshot = workspace.ContentSession!.Snapshot;
        var expectedHistory = workspace.ContentSession.GetHistorySnapshot();

        var replacement = await workflow.LoadAsync(
            replacementSource,
            _ => { },
            TestContext.Current.CancellationToken,
            createReplacementRequest: () => new SessionReplacementRequest("replacement.mpls", true, false, true),
            confirmReplacement: (_, _) => ValueTask.FromResult(new SessionReplacementResult(
                cancelReplacement ? SessionReplacementAction.Cancel : SessionReplacementAction.Continue)));

        Assert.Equal(cancelReplacement ? LoadWorkflowState.Cancelled : LoadWorkflowState.Failed, replacement.State);
        Assert.Same(originalSource, workspace.CurrentSource);
        Assert.Same(expectedSession, workspace.ClipSession);
        Assert.Equal(1, workspace.ClipSession!.SelectedIndex);
        Assert.Same(expectedSnapshot.Document, workspace.ContentSession!.Snapshot.Document);
        Assert.Equal(expectedSnapshot.BaseToken, workspace.ContentSession.Snapshot.BaseToken);
        var retainedHistory = workspace.ContentSession.GetHistorySnapshot();
        Assert.Equal(expectedHistory.RootId, retainedHistory.RootId);
        Assert.Equal(expectedHistory.CursorId, retainedHistory.CursorId);
        Assert.Equal(expectedHistory.Nodes.Select(static node => node.Id), retainedHistory.Nodes.Select(static node => node.Id));

        var reload = await workflow.LoadAsync(workspace.CurrentSource!, _ => { }, TestContext.Current.CancellationToken);
        Assert.Equal(LoadWorkflowState.Succeeded, reload.State);
        Assert.Same(originalSource, loader.LoadedSources[^1]);
    }

    [Fact]
    public async Task StaleLoadAndAppendResultsDoNotPublishIntoANewerSession()
    {
        var initialSource = new BufferedChapterSource("initial.mpls", [1]);
        var slowSource = new BufferedChapterSource("slow.mpls", [2]);
        var newerSource = new BufferedChapterSource("newer.mpls", [3]);
        var appendSource = new BufferedChapterSource("append.mpls", [4]);
        var loader = new DelayedSourceLoader();
        loader.Complete(initialSource, CreateImportResult(ChapterImportFormat.Mpls));
        loader.Complete(newerSource, CreateImportResult());
        var workspace = new ChapterWorkspace();
        var workflow = new LoadSaveWorkflow(workspace, new NoOpSaveService(), loader);
        await workflow.LoadAsync(initialSource, _ => { }, TestContext.Current.CancellationToken);

        var staleLoad = workflow.LoadAsync(slowSource, _ => { }, TestContext.Current.CancellationToken).AsTask();
        await loader.WaitUntilRequestedAsync(slowSource);
        await workflow.LoadAsync(newerSource, _ => { }, TestContext.Current.CancellationToken);
        var newestSource = workspace.CurrentSource;
        var newestSession = workspace.ClipSession;
        var newestSnapshot = workspace.ContentSession!.Snapshot;
        loader.Complete(slowSource, CreateImportResult());

        Assert.Equal(LoadWorkflowState.Stale, (await staleLoad).State);
        Assert.Same(newestSource, workspace.CurrentSource);
        Assert.Same(newestSession, workspace.ClipSession);
        Assert.Same(newestSnapshot.Document, workspace.ContentSession!.Snapshot.Document);
        Assert.Equal(newestSnapshot.BaseToken, workspace.ContentSession.Snapshot.BaseToken);

        var staleAppend = workflow.AppendAsync(appendSource, TestContext.Current.CancellationToken).AsTask();
        await loader.WaitUntilRequestedAsync(appendSource);
        var replacementDuringAppend = new BufferedChapterSource("replacement.mpls", [5]);
        loader.Complete(replacementDuringAppend, CreateImportResult());
        await workflow.LoadAsync(replacementDuringAppend, _ => { }, TestContext.Current.CancellationToken);
        var afterReplacement = workspace.ContentSession!.Snapshot;
        loader.Complete(appendSource, CreateImportResult(ChapterImportFormat.Mpls));

        Assert.Equal(AppendWorkflowState.Stale, (await staleAppend).State);
        Assert.Same(replacementDuringAppend, workspace.CurrentSource);
        Assert.Same(afterReplacement.Document, workspace.ContentSession!.Snapshot.Document);
        Assert.Equal(afterReplacement.BaseToken, workspace.ContentSession.Snapshot.BaseToken);
    }

    [Fact]
    public async Task DesktopLoaderRoutesLocalPathsToTheRuntimeLoadService()
    {
        var loadService = new CapturingLoadService();
        var loader = new DesktopChapterSourceLoader(loadService);
        var source = new LocalPathChapterSource(Path.Combine(Path.GetTempPath(), "chapter-source-test.txt"));

        await loader.LoadAsync(source, progress: null, TestContext.Current.CancellationToken);

        Assert.Equal(source.NormalizedPath, loadService.LoadedPath);
    }

    [Fact]
    public async Task DesktopLoaderReportsUnsupportedBufferedSources()
    {
        var loader = new DesktopChapterSourceLoader(new CapturingLoadService());

        var result = await loader.LoadAsync(
            new BufferedChapterSource("movie.txt", [1]),
            progress: null,
            TestContext.Current.CancellationToken);

        Assert.False(result.Success);
        Assert.Equal(ChapterDiagnosticCode.UnsupportedInput, Assert.Single(result.Diagnostics).Code);
    }

    private static ChapterImportResult CreateImportResult(
        ChapterImportFormat format = ChapterImportFormat.Ogm,
        int entryCount = 1)
    {
        var entries = Enumerable.Range(0, entryCount)
            .Select(index =>
            {
                var chapterSet = new ChapterSet(
                    $"movie{index}.txt",
                    $"movie{index}.txt",
                    format,
                    FrameRateValue.Approximate(24m),
                    TimeSpan.FromSeconds(1),
                    [new Chapter(1, TimeSpan.Zero, $"Opening {index}")]);
                return new ChapterImportEntry($"clip{index}", $"movie{index}.txt", chapterSet);
            })
            .ToArray();
        return ChapterImportResult.Succeeded(new ChapterImportSource("movie.mpls", entries));
    }

    private sealed class CapturingSourceLoader(ChapterImportResult result) : IChapterSourceLoader
    {
        public ChapterSourceDocument? LoadedSource { get; private set; }

        public ValueTask<ChapterImportResult> LoadAsync(
            ChapterSourceDocument source,
            IChapterImportProgressReporter? progress,
            CancellationToken cancellationToken)
        {
            LoadedSource = source;
            return ValueTask.FromResult(result);
        }
    }

    private sealed class QueuedSourceLoader(params ChapterImportResult[] results) : IChapterSourceLoader
    {
        private readonly Queue<ChapterImportResult> results = new(results);

        public List<ChapterSourceDocument> LoadedSources { get; } = [];

        public ValueTask<ChapterImportResult> LoadAsync(
            ChapterSourceDocument source,
            IChapterImportProgressReporter? progress,
            CancellationToken cancellationToken)
        {
            LoadedSources.Add(source);
            return ValueTask.FromResult(results.Dequeue());
        }
    }

    private sealed class DelayedSourceLoader : IChapterSourceLoader
    {
        private readonly Dictionary<ChapterSourceDocument, TaskCompletionSource<ChapterImportResult>> completions = [];

        public ValueTask<ChapterImportResult> LoadAsync(
            ChapterSourceDocument source,
            IChapterImportProgressReporter? progress,
            CancellationToken cancellationToken)
        {
            var completion = new TaskCompletionSource<ChapterImportResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (completions)
            {
                completions[source] = completion;
                if (completedBeforeRequest.Remove(source, out var result))
                {
                    completion.SetResult(result);
                }
            }

            return new ValueTask<ChapterImportResult>(completion.Task);
        }

        public void Complete(ChapterSourceDocument source, ChapterImportResult result)
        {
            lock (completions)
            {
                if (completions.TryGetValue(source, out var completion))
                {
                    completion.SetResult(result);
                    return;
                }

                completedBeforeRequest[source] = result;
            }
        }

        private readonly Dictionary<ChapterSourceDocument, ChapterImportResult> completedBeforeRequest = [];

        public async Task WaitUntilRequestedAsync(ChapterSourceDocument source)
        {
            while (true)
            {
                lock (completions)
                {
                    if (completions.ContainsKey(source))
                    {
                        return;
                    }
                }

                await Task.Yield();
            }
        }
    }

    private sealed class CapturingLoadService : IChapterLoadService
    {
        public string? LoadedPath { get; private set; }

        public ValueTask<ChapterImportResult> LoadAsync(string path, CancellationToken cancellationToken)
        {
            LoadedPath = path;
            return ValueTask.FromResult(CreateImportResult());
        }
    }

    private sealed class NoOpSaveService : IChapterSaveService
    {
        public ValueTask<ChapterExportResult> SaveAsync(
            ChapterSet info,
            ChapterSerializationOptions options,
            string? directory,
            CancellationToken cancellationToken,
            string? sourcePath = null) =>
            throw new NotSupportedException();
    }
}
