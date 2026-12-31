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
    public async Task LoadUpdatesStateAndClipSelection()
    {
        var load = new FakeLoadService(ImportResult("movie.mpls", Info(ChapterImportFormat.Mpls, "00001", new Chapter(1, TimeSpan.Zero, "A")), Info(ChapterImportFormat.Mpls, "00002", new Chapter(1, TimeSpan.FromSeconds(1), "B"))));
        var vm = CreateViewModel(load);

        await vm.LoadCommand.ExecuteAsync("movie.mpls");

        Assert.Equal("movie.mpls", vm.CurrentPath);
        Assert.Equal("movie.mpls", vm.DisplayPath);
        Assert.True(vm.IsClipSelectionVisible);
        Assert.Single(vm.Rows);
        Assert.Equal("0", vm.Rows[0].FramesInfo);
        Assert.True(vm.Rows[0].IsFrameAccurate);
        Assert.Equal(2, vm.SelectedFrameRateIndex);
        Assert.Equal("Loaded 1 chapter", vm.StatusText);
        Assert.Equal(1, vm.Progress);
    }

    [Theory]
    [InlineData(SessionReplacementAction.Cancel)]
    [InlineData(SessionReplacementAction.Continue)]
    public async Task First_load_preserves_expression_draft_until_document_replacement(SessionReplacementAction action)
    {
        var load = new FakeLoadService(
            ImportResult("first.txt", Info(ChapterImportFormat.Ogm, "first.txt", new Chapter(1, TimeSpan.Zero, "First"))),
            ImportResult("second.txt", Info(ChapterImportFormat.Ogm, "second.txt", new Chapter(1, TimeSpan.Zero, "Second"))));
        var vm = CreateViewModel(load);
        vm.Expression = "t + 1";
        vm.ExpressionPresetId = "shift";
        vm.ExpressionSourceName = "shift.lua";

        await vm.LoadCommand.ExecuteAsync("first.txt");

        Assert.Equal("first.txt", vm.CurrentPath);
        Assert.Equal("t + 1", vm.Expression);
        Assert.Equal("shift", vm.ExpressionPresetId);
        Assert.Equal("shift.lua", vm.ExpressionSourceName);
        Assert.Equal("00:00:00.000", vm.Rows[0].TimeText);
        Assert.Single(vm.HistoryEntries);

        vm.SessionReplacementConfirmation = (_, _) => ValueTask.FromResult(new SessionReplacementResult(action));
        await vm.LoadCommand.ExecuteAsync("second.txt");

        var replaced = action == SessionReplacementAction.Continue;
        Assert.Equal(replaced ? "second.txt" : "first.txt", vm.CurrentPath);
        Assert.Equal(replaced ? "t" : "t + 1", vm.Expression);
        Assert.Equal(replaced ? string.Empty : "shift", vm.ExpressionPresetId);
        Assert.Equal(replaced ? string.Empty : "shift.lua", vm.ExpressionSourceName);
    }

    [Fact]
    public async Task Cancelled_replacement_keeps_current_document_and_history()
    {
        var load = new FakeLoadService(
            ImportResult("first.txt", Info(ChapterImportFormat.Ogm, "first.txt", new Chapter(1, TimeSpan.Zero, "First"))),
            ImportResult("second.txt", Info(ChapterImportFormat.Ogm, "second.txt", new Chapter(1, TimeSpan.Zero, "Second"))));
        var vm = CreateViewModel(load);
        await vm.LoadCommand.ExecuteAsync("first.txt");
        await vm.EditNameCommand.ExecuteAsync(new ChapterCellEdit(0, "Keep this edit"));
        await vm.PreviewContentOptionsCommand.ExecuteAsync();
        Assert.True(vm.IsContentPreviewPending);
        var beforeHistory = vm.HistoryEntries.ToArray();
        SessionReplacementRequest? request = null;
        vm.SessionReplacementConfirmation = (received, _) =>
        {
            request = received;
            return ValueTask.FromResult(new SessionReplacementResult(SessionReplacementAction.Cancel));
        };

        await vm.LoadCommand.ExecuteAsync("second.txt");

        Assert.Equal("first.txt", vm.CurrentPath);
        Assert.Equal("Keep this edit", vm.Rows[0].Name);
        Assert.True(vm.IsContentPreviewPending);
        Assert.Equal(beforeHistory.Select(entry => entry.Id), vm.HistoryEntries.Select(entry => entry.Id));
        Assert.Equal("The current document session is unchanged.", vm.StatusText);
        var capturedRequest = Assert.IsType<SessionReplacementRequest>(request);
        Assert.Equal("second.txt", capturedRequest.SourceName);
        Assert.True(capturedRequest.HasHistory);
        Assert.True(capturedRequest.HasPendingContentPreview);
        Assert.True(capturedRequest.HasUnexportedContent);
    }

    [Fact]
    public async Task Successful_save_marks_only_the_captured_state_exported_and_keeps_history()
    {
        var vm = CreateViewModel();
        await vm.LoadCommand.ExecuteAsync("movie.txt");
        Assert.True(vm.RequiresSessionLossConfirmation);
        Assert.True(vm.HasUnexportedContent);
        await vm.EditNameCommand.ExecuteAsync(new ChapterCellEdit(0, "Edited"));
        Assert.True(vm.RequiresSessionLossConfirmation);
        var historyCount = vm.HistoryEntries.Count;

        await vm.SaveCommand.ExecuteAsync();

        Assert.False(vm.HasUnexportedContent);
        Assert.True(vm.RequiresSessionLossConfirmation);
        Assert.Equal(historyCount, vm.HistoryEntries.Count);
        await vm.EditNameCommand.ExecuteAsync(new ChapterCellEdit(0, "Later edit"));
        Assert.True(vm.RequiresSessionLossConfirmation);
    }

    [Fact]
    public async Task Replacement_rechecks_confirmation_after_document_changes_during_dialog()
    {
        var load = new FakeLoadService(
            ImportResult("first.txt", Info(ChapterImportFormat.Ogm, "first.txt", new Chapter(1, TimeSpan.Zero, "First"))),
            ImportResult("second.txt", Info(ChapterImportFormat.Ogm, "second.txt", new Chapter(1, TimeSpan.Zero, "Second"))));
        var vm = CreateViewModel(load);
        await vm.LoadCommand.ExecuteAsync("first.txt");
        var firstHistoryRoot = vm.HistoryEntries[0].Id;
        var confirmations = 0;
        vm.SessionReplacementConfirmation = async (request, token) =>
        {
            Assert.Equal("second.txt", request.SourceName);
            confirmations++;
            if (confirmations == 1)
            {
                await vm.EditNameCommand.ExecuteAsync(new ChapterCellEdit(0, "Changed during confirmation"), token);
            }

            return new SessionReplacementResult(SessionReplacementAction.Continue);
        };

        await vm.LoadCommand.ExecuteAsync("second.txt");

        Assert.Equal(2, confirmations);
        Assert.Equal("second.txt", vm.CurrentPath);
        Assert.Equal("Second", vm.Rows[0].Name);
        Assert.NotEqual(firstHistoryRoot, vm.HistoryEntries[0].Id);
    }

    [Fact]
    public async Task HistoryUndoRedoAndArbitraryNavigationRefreshTheCommittedRows()
    {
        var vm = CreateViewModel();
        await vm.LoadCommand.ExecuteAsync("movie.txt");

        await vm.EditNameCommand.ExecuteAsync(new ChapterCellEdit(0, "Changed"));
        var changedNode = Assert.Single(vm.HistoryEntries, entry => entry.IsCurrent);
        Assert.Equal("Changed", vm.Rows[0].Name);
        Assert.True(vm.CanUndo);
        Assert.Contains("Edit name", vm.UndoDescription, StringComparison.OrdinalIgnoreCase);

        await vm.UndoCommand.ExecuteAsync();
        Assert.Equal("Intro", vm.Rows[0].Name);
        Assert.True(vm.CanRedo);
        Assert.Equal("Edit undone", vm.StatusText);

        await vm.RedoCommand.ExecuteAsync();
        Assert.Equal("Changed", vm.Rows[0].Name);
        Assert.Equal("Edit redone", vm.StatusText);

        await vm.NavigateHistoryCommand.ExecuteAsync(changedNode.Id);
        Assert.Equal("Changed", vm.Rows[0].Name);
        Assert.Contains(vm.HistoryEntries, entry => entry.IsCurrent && entry.Id == changedNode.Id);
    }

    [Fact]
    public async Task HistoryNavigationToAnotherBranchReportsTheRestoredDocument()
    {
        var vm = CreateViewModel();
        await vm.LoadCommand.ExecuteAsync("movie.txt");

        await vm.EditNameCommand.ExecuteAsync(new ChapterCellEdit(0, "First edit"));
        var firstBranch = Assert.Single(vm.HistoryEntries, entry => entry.IsCurrent).Id;
        await vm.UndoCommand.ExecuteAsync();
        Assert.Equal("Edit undone", vm.StatusText);

        await vm.EditNameCommand.ExecuteAsync(new ChapterCellEdit(0, "Second edit"));
        Assert.Equal("Second edit", vm.Rows[0].Name);

        await vm.NavigateHistoryCommand.ExecuteAsync(firstBranch);

        Assert.Equal("First edit", vm.Rows[0].Name);
        Assert.Contains(vm.HistoryEntries, entry => entry.IsCurrent && entry.Id == firstBranch);
        Assert.Equal("Document restored to the selected node.", vm.StatusText);
    }

    [Fact]
    public async Task Applied_expression_keeps_its_captured_script_and_publication_time_through_undo_redo()
    {
        var save = new FakeSaveService();
        var vm = CreateViewModel(saveService: save);
        await vm.LoadCommand.ExecuteAsync("movie.txt");
        var candidate = vm.ToolSession.ContentOperations.PrepareExpression("t + 1");

        vm.Expression = "t + 9";
        var applied = await vm.ToolSession.ContentOperations.ApplyAsync(candidate);

        Assert.Equal(TransactionOutcomeKind.Committed, applied.Kind);
        Assert.Equal("00:00:01.000", vm.Rows[0].TimeText);
        var (committedNode, committedDetails) = await CurrentHistoryDetailsAsync(vm);
        Assert.Equal("expression.apply", committedNode.Operation!.Kind);
        Assert.Equal("t + 1", Assert.Single(committedNode.Operation.Parameters, parameter => parameter.Name == "script").Value);
        Assert.NotNull(committedNode.PublishedAt);
        Assert.Equal(committedNode.PublishedAt, committedDetails.PublishedAt);

        var retainedNodeCount = vm.ToolSession.History.Snapshot!.Nodes.Length;
        await vm.UndoCommand.ExecuteAsync();
        Assert.Equal("00:00:00.000", vm.Rows[0].TimeText);
        vm.Expression = "(";
        await vm.RedoCommand.ExecuteAsync();

        Assert.Equal("00:00:01.000", vm.Rows[0].TimeText);
        var (redoneNode, redoneDetails) = await CurrentHistoryDetailsAsync(vm);
        Assert.Equal(committedNode.Id, redoneNode.Id);
        Assert.Equal(committedNode.PublishedAt, redoneNode.PublishedAt);
        Assert.Equal(committedNode.PublishedAt, redoneDetails.PublishedAt);
        Assert.Equal("expression.apply", redoneNode.Operation!.Kind);
        Assert.Equal("t + 1", Assert.Single(redoneNode.Operation.Parameters, parameter => parameter.Name == "script").Value);
        Assert.Equal(retainedNodeCount, vm.ToolSession.History.Snapshot!.Nodes.Length);

        var preview = vm.BuildPreview();
        await vm.SaveCommand.ExecuteAsync();

        Assert.Contains("CHAPTER01=00:00:01.000", preview, StringComparison.Ordinal);
        Assert.DoesNotContain("CHAPTER01=00:00:02.000", preview, StringComparison.Ordinal);
        Assert.NotNull(save.LastInfo);
        Assert.Equal(TimeSpan.FromSeconds(1), save.LastInfo.Chapters[0].StartTime);
    }

    [Fact]
    public async Task Workspace_merge_split_and_append_commands_publish_structured_history_metadata()
    {
        var load = new FakeLoadService(
            ImportResult("base.mpls",
                InfoWithDuration(ChapterImportFormat.Mpls, "00001", TimeSpan.FromSeconds(2), new Chapter(1, TimeSpan.Zero, "A")),
                InfoWithDuration(ChapterImportFormat.Mpls, "00002", TimeSpan.FromSeconds(2), new Chapter(1, TimeSpan.FromSeconds(1), "B"))),
            ImportResult("append.mpls", InfoWithDuration(ChapterImportFormat.Mpls, "append", TimeSpan.FromSeconds(1), new Chapter(1, TimeSpan.Zero, "Append"))));
        var vm = CreateViewModel(load);
        await vm.LoadCommand.ExecuteAsync("base.mpls");

        await vm.CombineCommand.ExecuteAsync();
        var (merge, _) = await CurrentHistoryDetailsAsync(vm);
        Assert.Equal("workspace.merge", merge.Operation!.Kind);
        Assert.Equal("2", Assert.Single(merge.Operation.Parameters, parameter => parameter.Name == "trackCount").Value);
        Assert.NotNull(merge.PublishedAt);

        await vm.CombineCommand.ExecuteAsync();
        var (split, _) = await CurrentHistoryDetailsAsync(vm);
        Assert.Equal("workspace.split", split.Operation!.Kind);
        Assert.Equal("1", Assert.Single(split.Operation.Parameters, parameter => parameter.Name == "trackCount").Value);
        Assert.NotNull(split.PublishedAt);

        await vm.AppendMplsCommand.ExecuteAsync("append.mpls");
        var (append, _) = await CurrentHistoryDetailsAsync(vm);
        Assert.Equal("workspace.append", append.Operation!.Kind);
        Assert.Equal("append.mpls", Assert.Single(append.Operation.Parameters, parameter => parameter.Name == "sourcePath").Value);
        Assert.NotNull(append.PublishedAt);
    }

    [Fact]
    public async Task SingleMplsOptionStillShowsClipSelection()
    {
        var load = new FakeLoadService(ImportResult(
            "movie.mpls",
            Info(ChapterImportFormat.Mpls, "00001.m2ts", new Chapter(1, TimeSpan.Zero, "A"))));
        var vm = CreateViewModel(load);

        await vm.LoadCommand.ExecuteAsync("movie.mpls");

        Assert.Single(vm.ClipOptions);
        Assert.True(vm.IsClipSelectionVisible);
        Assert.Equal("00001.m2ts", vm.ClipDisplayOptions.Single().MainText);
    }

    [Fact]
    public async Task LoadAppliesProgressUpdatesBeforeCompletion()
    {
        var load = new FakeLoadService(ImportResult("movie.txt", Info(ChapterImportFormat.Ogm, "movie.txt", new Chapter(1, TimeSpan.Zero, "Intro"))))
        {
            OnLoad = progress => progress?.Report(new ChapterImportProgress(ChapterImportProgressPhase.ExportingChapters, 0.42))
        };
        var vm = CreateViewModel(load);
        var progressValues = new List<double>();
        var progressStatuses = new List<string>();
        vm.PropertyChanged += (_, args) =>
        {
            switch (args.PropertyName)
            {
                case nameof(MainWindowViewModel.Progress):
                    progressValues.Add(vm.Progress);
                    break;
                case nameof(MainWindowViewModel.StatusText):
                    progressStatuses.Add(vm.StatusText);
                    break;
            }
        };

        await vm.LoadCommand.ExecuteAsync("movie.txt");

        Assert.Contains(progressValues, value => value is > 0 and < 1);
        Assert.Contains("Loading source...", progressStatuses);
        Assert.Contains("Exporting chapter text...", progressStatuses);
        Assert.Equal(1, vm.Progress);
        Assert.False(vm.IsOperationRunning);
    }

    [Fact]
    public async Task OperationRunningHidesWhenProgressIsIdleOrComplete()
    {
        var load = new FakeLoadService(ImportResult("movie.txt", Info(ChapterImportFormat.Ogm, "movie.txt", new Chapter(1, TimeSpan.Zero, "Intro"))))
        {
            OnLoad = progress => progress?.Report(new ChapterImportProgress(ChapterImportProgressPhase.ParsingChapters, 0.5))
        };
        var vm = CreateViewModel(load);
        var runningValues = new List<bool>();
        vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MainWindowViewModel.IsOperationRunning))
            {
                runningValues.Add(vm.IsOperationRunning);
            }
        };

        Assert.False(vm.IsOperationRunning);
        await vm.LoadCommand.ExecuteAsync("movie.txt");

        Assert.Contains(true, runningValues);
        Assert.False(vm.IsOperationRunning);
        Assert.Equal(1, vm.Progress);
    }

    [Fact]
    public async Task AsyncLoadUpdatesObservableStateThroughViewModel()
    {
        var load = new AsyncLoadService(ImportResult(
            "movie.mpls",
            Info(ChapterImportFormat.Mpls, "00001", new Chapter(1, TimeSpan.Zero, "A")),
            Info(ChapterImportFormat.Mpls, "00002", new Chapter(1, TimeSpan.FromSeconds(1), "B"))));
        var vm = CreateViewModel(load);
        var rowNotifications = 0;
        var clipNotifications = 0;
        var statusNotifications = new List<string>();
        var progressNotifications = new List<double>();
        vm.Rows.CollectionChanged += (_, _) => rowNotifications++;
        vm.ClipOptions.CollectionChanged += (_, _) => clipNotifications++;
        vm.PropertyChanged += (_, args) =>
        {
            switch (args.PropertyName)
            {
                case nameof(MainWindowViewModel.StatusText):
                    statusNotifications.Add(vm.StatusText);
                    break;
                case nameof(MainWindowViewModel.Progress):
                    progressNotifications.Add(vm.Progress);
                    break;
            }
        };

        await vm.LoadCommand.ExecuteAsync("movie.mpls");

        Assert.True(load.CompletedAfterAwait);
        Assert.True(rowNotifications > 0);
        Assert.True(clipNotifications > 0);
        Assert.Equal(2, vm.ClipOptions.Count);
        Assert.Equal(0, vm.SelectedClipIndex);
        Assert.Single(vm.Rows);
        Assert.Equal("A", vm.Rows[0].Name);
        Assert.Equal("Loaded 1 chapter", vm.StatusText);
        Assert.Equal(1, vm.Progress);
        Assert.Contains("Parsing chapter text...", statusNotifications);
        Assert.Contains(progressNotifications, value => value is > 0 and < 1);
    }

    [Fact]
    public async Task OlderLoadResultDoesNotOverwriteNewerLoad()
    {
        var load = new ControlledLoadService(new Dictionary<string, ChapterImportResult>(StringComparer.Ordinal)
        {
            ["slow.txt"] = ImportResult("slow.txt", Info(ChapterImportFormat.Ogm, "slow.txt", new Chapter(1, TimeSpan.Zero, "Slow"))),
            ["fast.txt"] = ImportResult("fast.txt", Info(ChapterImportFormat.Ogm, "fast.txt", new Chapter(1, TimeSpan.Zero, "Fast")))
        });
        var vm = CreateViewModel(load);

        var slow = vm.LoadCommand.ExecuteAsync("slow.txt").AsTask();
        await load.WaitForRequestAsync("slow.txt");
        var fast = vm.DropPathLoadCommand.ExecuteAsync("fast.txt").AsTask();
        await load.WaitForRequestAsync("fast.txt");

        load.Complete("fast.txt");
        await fast;
        Assert.Equal("fast.txt", vm.CurrentPath);
        Assert.Equal("Fast", vm.Rows.Single().Name);

        load.Complete("slow.txt");
        await slow;

        Assert.Equal("fast.txt", vm.CurrentPath);
        Assert.Equal("Fast", vm.Rows.Single().Name);
    }

    [Fact]
    public async Task OlderAppendResultDoesNotOverwriteNewerLoad()
    {
        var load = new ControlledLoadService(new Dictionary<string, ChapterImportResult>(StringComparer.Ordinal)
        {
            ["base.mpls"] = ImportResult("base.mpls", Info(ChapterImportFormat.Mpls, "base", new Chapter(1, TimeSpan.Zero, "Base"))),
            ["append.mpls"] = ImportResult("append.mpls", Info(ChapterImportFormat.Mpls, "append", new Chapter(1, TimeSpan.Zero, "Append"))),
            ["new.txt"] = ImportResult("new.txt", Info(ChapterImportFormat.Ogm, "new.txt", new Chapter(1, TimeSpan.Zero, "New")))
        });
        var vm = CreateViewModel(load);

        var baseLoad = vm.LoadCommand.ExecuteAsync("base.mpls").AsTask();
        await load.WaitForRequestAsync("base.mpls");
        load.Complete("base.mpls");
        await baseLoad;

        var append = vm.AppendMplsCommand.ExecuteAsync("append.mpls").AsTask();
        await load.WaitForRequestAsync("append.mpls");
        var newerLoad = vm.LoadCommand.ExecuteAsync("new.txt").AsTask();
        await load.WaitForRequestAsync("new.txt");

        load.Complete("new.txt");
        await newerLoad;
        Assert.Equal("new.txt", vm.CurrentPath);
        Assert.Equal("New", vm.Rows.Single().Name);

        load.Complete("append.mpls");
        await append;

        Assert.Equal("new.txt", vm.CurrentPath);
        Assert.Equal("New", vm.Rows.Single().Name);
        Assert.False(vm.IsClipCombineChecked);
    }

    [Fact]
    public async Task LateProgressFromSupersededLoadIsIgnored()
    {
        var load = new ControlledLoadService(new Dictionary<string, ChapterImportResult>(StringComparer.Ordinal)
        {
            ["slow.txt"] = ImportResult("slow.txt", Info(ChapterImportFormat.Ogm, "slow.txt", new Chapter(1, TimeSpan.Zero, "Slow"))),
            ["fast.txt"] = ImportResult("fast.txt", Info(ChapterImportFormat.Ogm, "fast.txt", new Chapter(1, TimeSpan.Zero, "Fast")))
        });
        var vm = CreateViewModel(load);
        var progressAfterFast = new List<double>();

        var slow = vm.LoadCommand.ExecuteAsync("slow.txt").AsTask();
        await load.WaitForRequestAsync("slow.txt");

        // Use DropPathLoadCommand so the second load can start while LoadCommand is still executing.
        var fast = vm.DropPathLoadCommand.ExecuteAsync("fast.txt").AsTask();
        await load.WaitForRequestAsync("fast.txt");
        load.Complete("fast.txt");
        await fast;

        Assert.Equal("fast.txt", vm.CurrentPath);
        Assert.Equal(1, vm.Progress);

        vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MainWindowViewModel.Progress))
            {
                progressAfterFast.Add(vm.Progress);
            }
        };

        // Late progress from the superseded slow load must not move the newer session's progress.
        load.ReportProgress("slow.txt", new ChapterImportProgress(ChapterImportProgressPhase.ExportingChapters, 0.9));
        Assert.Equal(1, vm.Progress);
        Assert.Empty(progressAfterFast);

        load.Complete("slow.txt");
        await slow;

        Assert.Equal("fast.txt", vm.CurrentPath);
        Assert.Equal("Fast", vm.Rows.Single().Name);
        Assert.Equal(1, vm.Progress);
        Assert.Empty(progressAfterFast);
    }

    [Fact]
    public async Task ClipDisplayOptionsExposeMainContentWithRemarksWithoutChangingSourceOptions()
    {
        var firstInfo = Info(
            ChapterImportFormat.Mpls,
            "00002.m2ts",
            [
                .. Enumerable.Range(1, 6)
                    .Select(index => new Chapter(index, TimeSpan.FromSeconds(index - 1), $"A{index}"))
            ]);
        var secondInfo = Info(
            ChapterImportFormat.Mpls,
            "00003.m2ts",
            [
                .. Enumerable.Range(1, 8)
                    .Select(index => new Chapter(index, TimeSpan.FromSeconds(index - 1), $"B{index}"))
            ]);
        var load = new FakeLoadService(new ChapterImportResult(true, [
            new ChapterImportSource("movie.mpls", [
                new ChapterImportEntry("clip-0", "00002.m2ts", firstInfo),
                new ChapterImportEntry("clip-1", "00003.m2ts", secondInfo)
            ])
        ], []));
        var vm = CreateViewModel(load);

        await vm.LoadCommand.ExecuteAsync("movie.mpls");

        Assert.Equal("00002.m2ts", vm.ClipOptions[0].DisplayName);
        Assert.Equal("00002.m2ts", vm.ClipDisplayOptions[0].MainText);
        Assert.Equal("6 chapters", vm.ClipDisplayOptions[0].RemarkText);
        Assert.Equal("00002.m2ts（6 chapters）", vm.ClipDisplayOptions[0].DisplayText);

        await vm.SelectClipCommand.ExecuteAsync(1);

        Assert.Equal(1, vm.SelectedClipIndex);
        Assert.Equal("B1", vm.Rows[0].Name);
    }

    [Fact]
    public async Task CombineCommandTogglesMplsClipsBetweenCombinedAndSplitOptions()
    {
        var load = new FakeLoadService(ImportResult(
            "movie.mpls",
            Info(ChapterImportFormat.Mpls, "00001", new Chapter(1, TimeSpan.Zero, "A"), new Chapter(2, TimeSpan.FromSeconds(10), "B")),
            Info(ChapterImportFormat.Mpls, "00002", new Chapter(1, TimeSpan.Zero, "C"), new Chapter(2, TimeSpan.FromSeconds(5), "D"))));
        var vm = CreateViewModel(load);

        await vm.LoadCommand.ExecuteAsync("movie.mpls");
        await vm.CombineCommand.ExecuteAsync();

        Assert.True(vm.IsClipCombineChecked);
        Assert.True(vm.IsClipSelectionVisible);
        Assert.True(vm.CanCombine);
        Assert.Single(vm.ClipOptions);
        Assert.Equal(4, vm.Rows.Count);
        Assert.Equal(["A", "B", "C", "D"], vm.Rows.Select(static row => row.Name).ToArray());

        await vm.CombineCommand.ExecuteAsync();

        Assert.False(vm.IsClipCombineChecked);
        Assert.True(vm.IsClipSelectionVisible);
        Assert.Equal(2, vm.ClipOptions.Count);
        Assert.Equal(0, vm.SelectedClipIndex);
        Assert.Equal(["A"], vm.Rows.Select(static row => row.Name).ToArray());
        await vm.SelectClipCommand.ExecuteAsync(1);
        Assert.Equal(["B", "C", "D"], vm.Rows.Select(static row => row.Name).ToArray());
    }

    [Fact]
    public async Task LoadMplsRaisesSelectedClipIndexChangeAfterClipOptionsPopulate()
    {
        var load = new FakeLoadService(ImportResult(
            "movie.mpls",
            Info(ChapterImportFormat.Mpls, "00001", new Chapter(1, TimeSpan.Zero, "A")),
            Info(ChapterImportFormat.Mpls, "00002", new Chapter(1, TimeSpan.FromSeconds(1), "B"))));
        var vm = CreateViewModel(load);
        var indexNotifications = new List<int>();
        ((INotifyPropertyChanged)vm).PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MainWindowViewModel.SelectedClipIndex))
            {
                indexNotifications.Add(vm.SelectedClipIndex);
            }
        };

        await vm.LoadCommand.ExecuteAsync("movie.mpls");

        Assert.Equal(2, vm.ClipOptions.Count);
        Assert.Equal(0, vm.SelectedClipIndex);
        Assert.NotEmpty(indexNotifications);
        Assert.Equal(0, indexNotifications[^1]);
    }

    [Fact]
    public async Task LoadAfterPreviousLoadRaisesSelectedClipIndexNotification()
    {
        var firstLoad = ImportResult(
            "first.mpls",
            Info(ChapterImportFormat.Mpls, "00001", new Chapter(1, TimeSpan.Zero, "A")),
            Info(ChapterImportFormat.Mpls, "00002", new Chapter(1, TimeSpan.FromSeconds(1), "B")));
        var secondLoad = ImportResult(
            "second.mpls",
            Info(ChapterImportFormat.Mpls, "00010", new Chapter(1, TimeSpan.Zero, "X")),
            Info(ChapterImportFormat.Mpls, "00020", new Chapter(1, TimeSpan.FromSeconds(2), "Y")),
            Info(ChapterImportFormat.Mpls, "00030", new Chapter(1, TimeSpan.FromSeconds(4), "Z")));
        var load = new FakeLoadService(firstLoad, secondLoad);
        var vm = CreateViewModel(load);

        await vm.LoadCommand.ExecuteAsync("first.mpls");
        await vm.SelectClipCommand.ExecuteAsync(1);
        Assert.Equal(1, vm.SelectedClipIndex);

        var notifications = new List<int>();
        ((INotifyPropertyChanged)vm).PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MainWindowViewModel.SelectedClipIndex))
            {
                notifications.Add(vm.SelectedClipIndex);
            }
        };

        await vm.LoadCommand.ExecuteAsync("second.mpls");

        Assert.Equal(3, vm.ClipOptions.Count);
        Assert.Equal(0, vm.SelectedClipIndex);
        Assert.Contains(0, notifications);
        Assert.Equal(0, notifications[^1]);
    }

    [Fact]
    public async Task ScalarStateChangesRaisePropertyNotifications()
    {
        var vm = CreateViewModel();
        var changed = new List<string?>();
        Assert.IsType<INotifyPropertyChanged>(vm, exactMatch: false);
        vm.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        await vm.LoadCommand.ExecuteAsync("movie.txt");
        vm.SaveFormat = ChapterExportFormat.Json;
        vm.XmlLanguage = "jpn";
        vm.AutoGenerateNames = true;
        vm.SetFrameOptions(frameRateIndex: 2, roundFrames: false);

        Assert.Contains(nameof(MainWindowViewModel.CurrentPath), changed);
        Assert.Contains(nameof(MainWindowViewModel.DisplayPath), changed);
        Assert.Contains(nameof(MainWindowViewModel.StatusText), changed);
        Assert.Contains(nameof(MainWindowViewModel.Progress), changed);
        Assert.Contains(nameof(MainWindowViewModel.SaveFormat), changed);
        Assert.Contains(nameof(MainWindowViewModel.XmlLanguage), changed);
        Assert.Contains(nameof(MainWindowViewModel.AutoGenerateNames), changed);
        Assert.Contains(nameof(MainWindowViewModel.RoundFrames), changed);
        Assert.Contains(nameof(MainWindowViewModel.SelectedFrameRateIndex), changed);
        Assert.Contains(nameof(MainWindowViewModel.IsXmlLanguageEnabled), changed);
    }
}
