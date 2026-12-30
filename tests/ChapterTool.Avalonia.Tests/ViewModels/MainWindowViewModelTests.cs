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

public sealed class MainWindowViewModelTests
{
    [Fact]
    public void StartsWithoutSource()
    {
        var vm = CreateViewModel();

        Assert.Equal(string.Empty, vm.CurrentPath);
        Assert.Empty(vm.Rows);
        Assert.False(vm.IsClipSelectionVisible);
        Assert.False(vm.IsAdvancedPanelExpanded);
        Assert.Equal(ChapterExportFormat.Txt, vm.SaveFormat);
        Assert.False(vm.SaveCommand.CanExecute());
    }

    [Theory]
    [InlineData("round", Core.Editing.FrameDisplayMode.Round, true)]
    [InlineData("decimal-places", Core.Editing.FrameDisplayMode.DecimalPlaces, false)]
    [InlineData("full-precision", Core.Editing.FrameDisplayMode.FullPrecision, false)]
    public async Task Startup_initializes_frame_display_from_saved_preference(
        string savedMode,
        Core.Editing.FrameDisplayMode expectedMode,
        bool expectedRoundFrames)
    {
        var store = new FakeSettingsStore(new AppSettings(
            FrameDisplayMode: savedMode,
            FrameDecimalPlaces: 6,
            ShowRepeatingFrameDecimals: true));
        var vm = CreateViewModel(settingsStore: store);

        await vm.LoadSettingsAsync(CancellationToken.None);

        Assert.Equal(expectedRoundFrames, vm.RoundFrames);
        Assert.Equal(expectedMode, vm.EditingOptions.FrameDisplay);
        Assert.Equal(6, vm.EditingOptions.FrameDecimalPlaces);
        Assert.True(vm.ShowRepeatingFrameDecimals);
        Assert.Equal(savedMode, store.Current.Application.FrameDisplayMode);
    }

    [Fact]
    public async Task Main_window_rounding_toggle_is_session_only()
    {
        var store = new FakeSettingsStore(new AppSettings(
            FrameDisplayMode: "full-precision",
            FrameDecimalPlaces: 6));
        var vm = CreateViewModel(settingsStore: store);

        await vm.LoadSettingsAsync(CancellationToken.None);
        vm.RoundFrames = true;

        Assert.Equal(Core.Editing.FrameDisplayMode.Round, vm.EditingOptions.FrameDisplay);
        Assert.Equal("full-precision", store.Current.Application.FrameDisplayMode);

        vm.RoundFrames = false;

        Assert.Equal(Core.Editing.FrameDisplayMode.FullPrecision, vm.EditingOptions.FrameDisplay);
        Assert.Equal("full-precision", store.Current.Application.FrameDisplayMode);
    }

    [Fact]
    public void ConstructsDocumentedCommands()
    {
        var vm = CreateViewModel();

        Assert.NotNull(vm.LoadCommand);
        Assert.NotNull(vm.ReloadCommand);
        Assert.NotNull(vm.AppendMplsCommand);
        Assert.NotNull(vm.DropPathLoadCommand);
        Assert.NotNull(vm.SaveCommand);
        Assert.NotNull(vm.RefreshCommand);
        Assert.NotNull(vm.ChangeFpsCommand);
        Assert.NotNull(vm.SelectClipCommand);
        Assert.NotNull(vm.CombineCommand);
        Assert.NotNull(vm.EditTimeCommand);
        Assert.NotNull(vm.EditNameCommand);
        Assert.NotNull(vm.EditFrameCommand);
        Assert.NotNull(vm.DeleteCommand);
        Assert.NotNull(vm.InsertCommand);
        Assert.NotNull(vm.PreviewCommand);
        Assert.NotNull(vm.LogCommand);
        Assert.NotNull(vm.SettingsCommand);
        Assert.NotNull(vm.LanguageCommand);
        Assert.NotNull(vm.ExpressionCommand);
        Assert.NotNull(vm.TemplateNamesCommand);
        Assert.NotNull(vm.ZonesCommand);
        Assert.NotNull(vm.ForwardShiftCommand);
        Assert.NotNull(vm.OpenRelatedMediaCommand);
    }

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

    [Fact]
    public void XmlLanguageIsEnabledOnlyForXmlExport()
    {
        var vm = CreateViewModel();

        Assert.False(vm.IsXmlLanguageEnabled);

        vm.SaveFormat = ChapterExportFormat.Xml;
        Assert.True(vm.IsXmlLanguageEnabled);

        vm.SaveFormat = ChapterExportFormat.Txt;
        Assert.False(vm.IsXmlLanguageEnabled);
    }

    [Fact]
    public void XmlLanguageOptionsIncludeLegacyAndIsoCodes()
    {
        var vm = CreateViewModel();

        Assert.Equal(["und", "zh", "ja", "en", "jpn"], vm.XmlLanguageOptions.Take(5));
        Assert.Contains("fr", vm.XmlLanguageOptions);
        Assert.Equal(
            vm.XmlLanguageOptions.Count,
            vm.XmlLanguageOptions.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void XmlLanguageDisplayOptionsExposeReadableNamesWithoutChangingCodes()
    {
        var vm = CreateViewModel();

        var index = vm.XmlLanguageOptions.ToList().IndexOf("jpn");
        var entry = vm.XmlLanguageDisplayOptions[index];

        Assert.Equal("jpn", entry.MainText);
        Assert.Equal("Japanese", entry.RemarkText);
        Assert.Equal("jpn（Japanese）", entry.DisplayText);

        vm.XmlLanguageIndex = index;

        Assert.Equal("jpn", vm.XmlLanguage);
    }

    [Fact]
    public void XmlLanguageIndexUpdatesSelectedLanguage()
    {
        var vm = CreateViewModel();
        var index = vm.XmlLanguageOptions.ToList().IndexOf("jpn");

        vm.XmlLanguageIndex = index;

        Assert.Equal("jpn", vm.XmlLanguage);
        Assert.Equal(index, vm.XmlLanguageIndex);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    public void XmlLanguageIndexOutOfRangeDoesNotChangeSelectedLanguage(int index)
    {
        var vm = CreateViewModel();
        vm.XmlLanguage = "und";

        vm.XmlLanguageIndex = index;

        Assert.Equal("und", vm.XmlLanguage);
    }

    [Fact]
    public async Task ChapterTextDocumentReaderDetectsUtf8Bom()
    {
        var path = Path.Combine(Path.GetTempPath(), "ChapterTool.Tests", Guid.NewGuid().ToString("N"), "names.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, [0xEF, 0xBB, 0xBF, .. "Opening\nMiddle"u8.ToArray()]);

        try
        {
            var text = ChapterTextDocumentReader.Decode(new ChapterTextDocument("names.txt", await File.ReadAllBytesAsync(path)));

            Assert.Equal("Opening\nMiddle", text);
            Assert.DoesNotContain("\uFEFF", text, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }

    [Fact]
    public async Task LoadChapterNameTemplateFromDocumentUpdatesNamingState()
    {
        var directory = Path.Combine(Path.GetTempPath(), "ChapterTool.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "names.txt");
        await File.WriteAllTextAsync(path, "Opening\nMiddle\nFinale");
        var log = new ApplicationLogPanelProvider();
        var vm = CreateViewModel(logService: log);

        try
        {
            await vm.LoadChapterNameTemplateAsync(await ReadTemplateDocumentAsync(path), TestContext.Current.CancellationToken);

            Assert.Equal("Opening\nMiddle\nFinale", vm.ChapterNameTemplateText);
            Assert.Equal("names.txt", vm.ChapterNameTemplateStatus);
            Assert.Equal(2, vm.ChapterNameModeIndex);
            Assert.True(vm.UseTemplateNames);
            Assert.Contains("Loaded template", vm.StatusText, StringComparison.Ordinal);
            Assert.Contains(log.Entries, static entry =>
                entry.Event.Name == "Template.Loaded" && entry.Message.StartsWith("Loaded chapter name template", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task LoadingChapterNameTemplateWithDocumentPreparesContentPreview()
    {
        var directory = Path.Combine(Path.GetTempPath(), "ChapterTool.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "names.txt");
        await File.WriteAllTextAsync(path, "Opening\nMiddle\nFinale");
        var vm = CreateViewModel();

        try
        {
            await vm.LoadCommand.ExecuteAsync("movie.txt");
            var historyNodeCount = vm.ToolSession.History.Snapshot!.Nodes.Length;

            await vm.LoadChapterNameTemplateAsync(await ReadTemplateDocumentAsync(path), TestContext.Current.CancellationToken);

            Assert.True(vm.IsContentPreviewPending);
            Assert.True(vm.CanApplyContentPreview);
            Assert.Equal("Intro", vm.Rows[0].Name);
            Assert.Equal(historyNodeCount, vm.ToolSession.History.Snapshot!.Nodes.Length);

            await vm.ApplyContentPreviewCommand.ExecuteAsync();

            Assert.Equal("Opening", vm.Rows[0].Name);
            Assert.Equal(historyNodeCount + 1, vm.ToolSession.History.Snapshot!.Nodes.Length);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task InvalidUtf8TemplateKeepsPreviousTemplateState()
    {
        var log = new ApplicationLogPanelProvider();
        var vm = CreateViewModel(logService: log);
        vm.ChapterNameTemplateText = "KeepMe";
        vm.ChapterNameTemplateStatus = "keep.txt";
        vm.ChapterNameModeIndex = 2;

        await vm.LoadChapterNameTemplateAsync(
            new ChapterTextDocument("invalid.txt", [0xC3, 0x28]),
            TestContext.Current.CancellationToken);

        Assert.Equal("KeepMe", vm.ChapterNameTemplateText);
        Assert.Equal("keep.txt", vm.ChapterNameTemplateStatus);
        Assert.Equal(2, vm.ChapterNameModeIndex);
        Assert.Contains("Failed to load chapter name template", vm.StatusText, StringComparison.Ordinal);
        Assert.Contains(log.Entries, static entry =>
            entry.Event.Name == "Template.LoadFailed" && entry.Message.StartsWith("Failed to load chapter name template", StringComparison.Ordinal));
    }

    [Fact]
    public async Task InvalidUtf8TemplateKeepsAutoGenerateNames()
    {
        var vm = CreateViewModel();
        vm.AutoGenerateNames = true;

        await vm.LoadChapterNameTemplateAsync(
            new ChapterTextDocument("invalid.txt", [0xC3, 0x28]),
            TestContext.Current.CancellationToken);

        Assert.True(vm.AutoGenerateNames);
        Assert.Equal(0, vm.ChapterNameModeIndex);
    }

    [Fact]
    public void SettingChapterNameModeIndexToCurrentValueDoesNotClearAutoGenerateNames()
    {
        var vm = CreateViewModel();
        vm.AutoGenerateNames = true;

        vm.ChapterNameModeIndex = 0;

        Assert.True(vm.AutoGenerateNames);
        Assert.Equal(0, vm.ChapterNameModeIndex);
    }

    [Fact]
    public async Task LoadImportSummaryFoldsGroupAndEntryRecordsIntoStructuredState()
    {
        var log = new ApplicationLogPanelProvider();
        var firstInfo = Info(ChapterImportFormat.Mpls, "00001", new Chapter(1, TimeSpan.Zero, "A"));
        var secondInfo = Info(ChapterImportFormat.Mpls, "00002", new Chapter(1, TimeSpan.FromSeconds(10), "B"));
        var load = new FakeLoadService(new ChapterImportResult(true, [new ChapterImportSource("movie.mpls", [
            new ChapterImportEntry(
                "entry-0",
                "00001.m2ts",
                firstInfo,
                MediaTracks:
                [
                    new ChapterImportMediaTrack("video", "h264/AVC, 1080p24/1.001 (16:9)", Codec: "h264/AVC", Format: "1080p24/1.001", AspectRatio: "16:9"),
                    new ChapterImportMediaTrack("audio", "RAW/PCM, [jpn], stereo, 48kHz", Codec: "RAW/PCM", Language: "jpn", Channels: "stereo", SampleRate: "48kHz")
                ],
                ImportDisplayName: "movie.mpls, 00001.m2ts, 0:00:00"),
            new ChapterImportEntry("entry-1", "00002.m2ts", secondInfo)
        ])], []));
        var vm = CreateViewModel(load, logService: log);

        await vm.LoadCommand.ExecuteAsync("movie.mpls");

        var summary = Assert.Single(log.Entries, static entry =>
            entry.Event.Name == "Load.Completed" && entry.Message.StartsWith("Load completed", StringComparison.Ordinal));
        Assert.DoesNotContain(log.Entries, static entry =>
            entry.Event.Name == "Load.Diagnostic" && entry.Message.StartsWith("Load diagnostic", StringComparison.Ordinal));
        Assert.Contains(
            "1) movie.mpls, 00001.m2ts, 0:00:00",
            summary.Detail,
            StringComparison.Ordinal);
        var importGroups = summary.Properties!.First(static p => p.Name == "importGroups").Value.ArrayValue;
        var group = Assert.Single(importGroups).ObjectValue;
        Assert.Equal("movie.mpls", group.First(static p => p.Name == "sourcePath").Value.ToDisplayString());
        var entries = group.First(static p => p.Name == "entries").Value.ArrayValue;
        Assert.Equal(2, entries.Count);
        Assert.Equal("entry-0", entries[0].ObjectValue.First(static p => p.Name == "id").Value.ToDisplayString());
        Assert.Equal("entry-1", entries[1].ObjectValue.First(static p => p.Name == "id").Value.ToDisplayString());
        var tracks = entries[0].ObjectValue.First(static p => p.Name == "mediaTracks").Value.ArrayValue;
        Assert.Equal("h264/AVC, 1080p24/1.001 (16:9)", tracks[0].ObjectValue.First(static p => p.Name == "summary").Value.ToDisplayString());
    }

    [Fact]
    public async Task LoadImportSummaryFoldsInformationDiagnosticsWithoutCreatingListEntries()
    {
        var diagnostic = new ChapterDiagnostic(
            DiagnosticSeverity.Info,
            ChapterDiagnosticCode.ClpiFileLoaded,
            "Loaded 12 CLPI files for 12 unique clips.",
            Arguments: new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["loadedCount"] = 12,
                ["clips"] = new object?[] { new Dictionary<string, object?> { ["clip"] = "00001" } }
            });
        var result = ImportResult(
            "index.bdmv",
            Info(ChapterImportFormat.Mpls, "00001", new Chapter(1, TimeSpan.Zero, "A"))) with
        {
            Diagnostics = [diagnostic]
        };
        var log = new ApplicationLogPanelProvider();
        var vm = CreateViewModel(new FakeLoadService(result), logService: log);

        await vm.LoadCommand.ExecuteAsync("index.bdmv");

        Assert.DoesNotContain(log.Entries, static entry =>
            entry.Event.Name == "Load.Diagnostic" && entry.Message.StartsWith("Load diagnostic", StringComparison.Ordinal));
        var summary = Assert.Single(log.Entries, static entry =>
            entry.Event.Name == "Load.Completed" && entry.Message.StartsWith("Load completed", StringComparison.Ordinal));
        var diagnostics = summary.Properties!.First(static p => p.Name == "importDiagnostics").Value.ArrayValue;
        var folded = Assert.Single(diagnostics).ObjectValue;
        Assert.Equal("Clpi.Available", folded.First(static p => p.Name == "code").Value.ToDisplayString());
        Assert.Equal("Loaded 12 CLPI files for 12 unique clips.", folded.First(static p => p.Name == "message").Value.ToDisplayString());
    }

    [Fact]
    public async Task LoadWithEmptyDisplayNameReportsNoSourceSelected()
    {
        var vm = CreateViewModel();

        await vm.LoadCommand.ExecuteAsync(new BufferedChapterSource(string.Empty, []));

        Assert.Contains("No source selected", vm.StatusText, StringComparison.Ordinal);
        Assert.False(vm.SaveCommand.CanExecute());
    }

    [Fact]
    public async Task LoadFailureReportsLoadFailedStatus()
    {
        var failed = new ChapterImportResult(
            false,
            [],
            [new ChapterDiagnostic(DiagnosticSeverity.Error, ChapterDiagnosticCode.Unavailable, "boom")]);
        var vm = CreateViewModel(new FakeLoadService(failed));

        await vm.LoadCommand.ExecuteAsync("bad.mpls");

        Assert.Contains("boom", vm.StatusText, StringComparison.Ordinal);
        Assert.False(vm.SaveCommand.CanExecute());
    }

    [Fact]
    public async Task Browser_source_read_failure_reports_diagnostic_and_preserves_document_and_history()
    {
        var vm = CreateViewModel(new FakeLoadService(
            ImportResult("first.txt", Info(ChapterImportFormat.Ogm, "first.txt", new Chapter(1, TimeSpan.Zero, "Keep")))));
        await vm.LoadCommand.ExecuteAsync("first.txt");
        var sourcePath = vm.CurrentPath;
        var rows = vm.Rows.Select(static row => (row.ChapterId, row.Name, row.TimeText)).ToArray();
        var history = vm.HistoryEntries.Select(static entry => entry.Id).ToArray();

        vm.ReportSourceReadFailure("Load",
        [
            new ChapterDiagnostic(
                DiagnosticSeverity.Error,
                ChapterDiagnosticCode.InputTooLarge,
                "The selected file exceeds the browser input limit.",
                "large.txt"),
        ]);

        Assert.Contains("exceeds the browser input limit", vm.StatusText, StringComparison.Ordinal);
        Assert.Equal(sourcePath, vm.CurrentPath);
        Assert.Equal(rows, vm.Rows.Select(static row => (row.ChapterId, row.Name, row.TimeText)));
        Assert.Equal(history, vm.HistoryEntries.Select(static entry => entry.Id));
    }

    [Fact]
    public async Task AppendMplsAfterSuccessfulLoadReportsAppendedStatus()
    {
        var load = new FakeLoadService(
            ImportResult("base.mpls", InfoWithDuration(ChapterImportFormat.Mpls, "base", TimeSpan.FromSeconds(1), new Chapter(1, TimeSpan.Zero, "Base"))),
            ImportResult("append.mpls", InfoWithDuration(ChapterImportFormat.Mpls, "append", TimeSpan.FromSeconds(1), new Chapter(1, TimeSpan.Zero, "Append"))));
        var vm = CreateViewModel(load);

        await vm.LoadCommand.ExecuteAsync("base.mpls");
        await vm.AppendMplsCommand.ExecuteAsync("append.mpls");

        Assert.Contains("Appended", vm.StatusText, StringComparison.Ordinal);
        Assert.True(vm.IsClipCombineChecked);
    }

    [Fact]
    public async Task AppendMplsFailureReportsAppendFailedStatus()
    {
        var failed = new ChapterImportResult(
            false,
            [],
            [new ChapterDiagnostic(DiagnosticSeverity.Error, ChapterDiagnosticCode.Unavailable, "boom")]);
        var load = new FakeLoadService(
            ImportResult("base.mpls", Info(ChapterImportFormat.Mpls, "base", new Chapter(1, TimeSpan.Zero, "Base"))),
            failed);
        var vm = CreateViewModel(load);

        await vm.LoadCommand.ExecuteAsync("base.mpls");
        await vm.AppendMplsCommand.ExecuteAsync("append.mpls");

        Assert.Contains("boom", vm.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EmptyTemplateReportsFailureWithoutChangingNamingMode()
    {
        var vm = CreateViewModel();
        var initialStatus = vm.StatusText;

        await vm.LoadChapterNameTemplateAsync(new ChapterTextDocument("empty.txt", []), TestContext.Current.CancellationToken);

        Assert.NotEqual(initialStatus, vm.StatusText);
        Assert.Contains("Failed to load chapter name template", vm.StatusText, StringComparison.Ordinal);
        Assert.Equal(0, vm.ChapterNameModeIndex);
    }

    [Fact]
    public async Task LoadChapterNameTemplateFromEmptyFileReportsFailure()
    {
        var directory = Path.Combine(Path.GetTempPath(), "ChapterTool.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "empty.txt");
        await File.WriteAllTextAsync(path, string.Empty);

        try
        {
            var vm = CreateViewModel();

            await vm.LoadChapterNameTemplateAsync(await ReadTemplateDocumentAsync(path), TestContext.Current.CancellationToken);

            Assert.Contains("Failed to load chapter name template", vm.StatusText, StringComparison.Ordinal);
            Assert.Equal(0, vm.ChapterNameModeIndex);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task LoadRaisesCommandAvailabilityChanges()
    {
        var vm = CreateViewModel();
        var saveChanges = 0;
        var reloadChanges = 0;
        vm.SaveCommand.CanExecuteChanged += (_, _) => saveChanges++;
        vm.ReloadCommand.CanExecuteChanged += (_, _) => reloadChanges++;

        await vm.LoadCommand.ExecuteAsync("movie.txt");

        Assert.True(vm.SaveCommand.CanExecute());
        Assert.True(vm.ReloadCommand.CanExecute());
        Assert.True(saveChanges > 0);
        Assert.True(reloadChanges > 0);
    }

    [Fact]
    public async Task RefreshCommandRecalculatesFramesFromSelectedFrameOptions()
    {
        var info = Info(ChapterImportFormat.Ogm, "movie.txt", new Chapter(1, TimeSpan.FromSeconds(0.5), "Intro"));
        var load = new FakeLoadService(ImportResult("movie.txt", info));
        var save = new FakeSaveService();
        var vm = CreateViewModel(load, save);

        await vm.LoadCommand.ExecuteAsync("movie.txt");
        vm.SetFrameOptions(frameRateIndex: 3, roundFrames: false);
        await vm.RefreshCommand.ExecuteAsync();
        await vm.SaveCommand.ExecuteAsync("out");

        Assert.Equal("12.5", vm.Rows[0].FramesInfo);
        Assert.True(vm.Rows[0].IsFrameNeutral);
        Assert.Equal(3, vm.SelectedFrameRateIndex);
        Assert.NotNull(save.LastInfo);
        Assert.Equal(info.Chapters[0].FramesInfo, save.LastInfo.Chapters[0].FramesInfo);
        Assert.Equal(info.Chapters[0].FrameAccuracy, save.LastInfo.Chapters[0].FrameAccuracy);
    }

    [Fact]
    public async Task ConfiguredFrameAccuracyToleranceControlsFrameStylingState()
    {
        var store = new FakeSettingsStore(new AppSettings(FrameAccuracyTolerance: 0.001m));
        var load = new FakeLoadService(ImportResult("movie.txt", Info(ChapterImportFormat.Ogm, "movie.txt", new Chapter(1, TimeSpan.FromSeconds(1.004), "Intro"))));
        var vm = CreateViewModel(load, settingsStore: store);

        await vm.LoadSettingsAsync(TestContext.Current.CancellationToken);
        await vm.LoadCommand.ExecuteAsync("movie.txt");
        vm.SetFrameOptions(frameRateIndex: 3, roundFrames: true);
        await vm.RefreshCommand.ExecuteAsync();

        Assert.Equal("25", vm.Rows[0].FramesInfo);
        Assert.True(vm.Rows[0].IsFrameInexact);

        store.Current = store.Current with
        {
            Application = store.Current.Application with { FrameAccuracyTolerance = 0.2m },
        };
        await vm.LoadSettingsAsync(TestContext.Current.CancellationToken);
        await vm.RefreshCommand.ExecuteAsync();

        Assert.True(vm.Rows[0].IsFrameAccurate);
    }

    [Fact]
    public async Task AutoFrameRateRunsDetectionAndUpdatesStatusText()
    {
        var info = Info(
            ChapterImportFormat.Ogm,
            "movie.txt",
            new Chapter(1, TimeSpan.Zero, "A"),
            new Chapter(2, TimeSpan.FromMilliseconds(40), "B"),
            new Chapter(3, TimeSpan.FromMilliseconds(80), "C")) with { FrameRate = FrameRateValue.Unknown };
        var load = new FakeLoadService(ImportResult("movie.txt", info));
        var vm = CreateViewModel(load);

        await vm.LoadCommand.ExecuteAsync("movie.txt");
        vm.SetFrameOptions(frameRateIndex: 0, roundFrames: false);

        Assert.Equal(0, vm.SelectedFrameRateIndex);
        Assert.Contains("Detected 25000 / 1000", vm.StatusText, StringComparison.Ordinal);
        Assert.Contains("High", vm.StatusText, StringComparison.Ordinal);
        Assert.Equal(25m, vm.DisplayFrameRate);
        Assert.Equal(new ChapterFrameRate(25, 1), vm.EffectiveFrameRateOption.Rate.RationalRate);
    }

    [Fact]
    public async Task AutoFrameRateUsesDetectedRationalForFramePresentationAndShift()
    {
        var info = Info(ChapterImportFormat.Ogm, "movie.txt",
            new Chapter(1, TimeSpan.Zero, "Opening"),
            new Chapter(2, TimeSpan.FromMilliseconds(52094), "Later")) with
        {
            FrameRate = FrameRateValue.Unknown
        };
        Assert.Equal("Fps23976", new FrameRateService().DetectDetailed(info, 0.15m).Option.Code);
        var settings = new FakeSettingsStore(new AppSettings(
            FrameDisplayMode: "full-precision",
            ShowRepeatingFrameDecimals: true));
        var vm = CreateViewModel(new FakeLoadService(ImportResult("movie.txt", info)), settingsStore: settings);
        await vm.LoadSettingsAsync(TestContext.Current.CancellationToken);

        await vm.LoadCommand.ExecuteAsync("movie.txt");
        vm.SetFrameOptions(frameRateIndex: 0, roundFrames: false);

        Assert.Equal(0, vm.SelectedFrameRateIndex);
        Assert.Equal(24000m / 1001m, vm.DisplayFrameRate);
        Assert.Equal("Fps23976", vm.EffectiveFrameRateOption.Code);
        Assert.Equal(new ChapterFrameRate(24000, 1001), vm.EffectiveFrameRateOption.Rate.RationalRate);
        Assert.Equal("006993", vm.Rows[1].FramePresentation?.RepeatingDigits);

        var detectedOnly = vm.ToolSession.ContentOperations.PrepareFrameShift(-1);
        Assert.False(detectedOnly.IsValid);
        Assert.Equal(FrameRateValue.Unknown, detectedOnly.Before.FrameRate);
        vm.SetFrameOptions(frameRateIndex: 1, roundFrames: false);

        var before = vm.ToolSession.ContentOperations.PrepareContentOptions()!.Before.Tracks[0].Chapters[1].StartTicks;
        var preview = vm.ToolSession.ContentOperations.PrepareFrameShift(-1);
        Assert.True(preview.IsValid, string.Join(Environment.NewLine, preview.Errors));
        var candidate = preview.Candidate.Tracks[0].Chapters[1].StartTicks;
        Assert.Equal(before + 417083, candidate);
    }

    [Fact]
    public async Task Saved_full_precision_cycle_display_applies_when_file_loads_after_startup()
    {
        var info = Info(ChapterImportFormat.Ogm, "movie.txt",
            new Chapter(1, TimeSpan.Zero, "Opening"),
            new Chapter(2, TimeSpan.FromMilliseconds(52094), "Later")) with
        {
            FrameRate = FrameRateValue.Rational(24000, 1001)
        };
        var settings = new FakeSettingsStore(new AppSettings(
            FrameDisplayMode: "full-precision",
            ShowRepeatingFrameDecimals: true));
        var vm = CreateViewModel(new FakeLoadService(ImportResult("movie.txt", info)), settingsStore: settings);

        await vm.LoadSettingsAsync(CancellationToken.None);
        await vm.LoadCommand.ExecuteAsync("movie.txt");

        Assert.False(vm.RoundFrames);
        Assert.Equal(Core.Editing.FrameDisplayMode.FullPrecision, vm.EditingOptions.FrameDisplay);
        Assert.Equal(new ChapterFrameRate(24000, 1001), vm.EffectiveFrameRateOption.Rate.RationalRate);
        Assert.Equal("006993", vm.Rows[1].FramePresentation?.RepeatingDigits);
    }

    [Fact]
    public async Task ManualFrameRateChoiceDoesNotEmitDetectedStatusText()
    {
        var info = Info(
            ChapterImportFormat.Ogm,
            "movie.txt",
            new Chapter(1, TimeSpan.Zero, "A"),
            new Chapter(2, TimeSpan.FromMilliseconds(40), "B"));
        var load = new FakeLoadService(ImportResult("movie.txt", info));
        var vm = CreateViewModel(load);

        await vm.LoadCommand.ExecuteAsync("movie.txt");
        vm.SetFrameOptions(frameRateIndex: 3, roundFrames: false);
        await vm.RefreshCommand.ExecuteAsync();

        Assert.Equal(3, vm.SelectedFrameRateIndex);
        Assert.DoesNotContain("Detected", vm.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChangeFpsCommandPreservesFramesWhenApplyingSelectedFrameRate()
    {
        var load = new FakeLoadService(ImportResult("movie.txt", Info(ChapterImportFormat.Ogm, "movie.txt", new Chapter(1, TimeSpan.FromSeconds(10), "A"))));
        var vm = CreateViewModel(load);

        await vm.LoadCommand.ExecuteAsync("movie.txt");
        var targetIndex = new FrameRateService().Options.Single(entry => entry.Code == "Fps5994").MplsFrameRateCode;
        vm.SetFrameOptions(frameRateIndex: targetIndex, roundFrames: true);
        await vm.ChangeFpsCommand.ExecuteAsync();

        Assert.True(vm.IsContentPreviewPending);
        Assert.Equal("00:00:10.000", vm.Rows[0].TimeText);
        await vm.ApplyContentPreviewCommand.ExecuteAsync();
        Assert.Equal("00:00:04.004", vm.Rows[0].TimeText);
        Assert.Equal("240", vm.Rows[0].FramesInfo);
        Assert.True(vm.Rows[0].IsFrameAccurate);
    }

    [Fact]
    public async Task ChangeFpsCommandKeepsUnknownSourceRateAndDisablesConversion()
    {
        var info = Info(ChapterImportFormat.Ogm, "movie.txt",
            new Chapter(1, TimeSpan.FromSeconds(10), "A")) with { FrameRate = FrameRateValue.Unknown };
        var vm = CreateViewModel(new FakeLoadService(ImportResult("movie.txt", info)));

        await vm.LoadCommand.ExecuteAsync("movie.txt");
        var targetIndex = new FrameRateService().Options.Single(option => option.Rate.ToDecimal() == 25).MplsFrameRateCode;
        vm.SetFrameOptions(targetIndex, roundFrames: true);
        var ticks = vm.Workspace.ContentSession!.Snapshot.Document.Tracks[0].Chapters[0].StartTicks;
        var historyCursor = vm.ToolSession.History.Snapshot!.CursorId;
        await vm.ChangeFpsCommand.ExecuteAsync();

        Assert.True(vm.IsContentPreviewPending);
        Assert.False(vm.CanApplyContentPreview, vm.ExpressionPreviewText);
        Assert.Contains(vm.Localizer.GetString("Expression.Value.NotSet"), vm.FrameRateReviewTooltip, StringComparison.Ordinal);
        Assert.Contains("25/1", vm.FrameRateReviewTooltip, StringComparison.Ordinal);
        Assert.Contains("unknown", vm.FrameRateReviewTooltip, StringComparison.OrdinalIgnoreCase);
        await vm.ApplyContentPreviewCommand.ExecuteAsync();

        Assert.Equal(FrameRateValue.Unknown, vm.Workspace.ContentSession.Snapshot.Document.FrameRate);
        Assert.Equal(ticks, vm.Workspace.ContentSession.Snapshot.Document.Tracks[0].Chapters[0].StartTicks);
        Assert.Equal(historyCursor, vm.ToolSession.History.Snapshot!.CursorId);
        Assert.True(vm.IsContentPreviewPending);
        Assert.Equal("00:00:10.000", vm.Rows[0].TimeText);
    }

    [Fact]
    public async Task ChangeFpsCommandLogsSourceAndSelectedTargetFrameRates()
    {
        var log = new ApplicationLogPanelProvider();
        var load = new FakeLoadService(ImportResult("movie.txt", Info(ChapterImportFormat.Ogm, "movie.txt", new Chapter(1, TimeSpan.FromSeconds(10), "A"))));
        var vm = CreateViewModel(load, logService: log);

        await vm.LoadCommand.ExecuteAsync("movie.txt");
        var targetIndex = new FrameRateService().Options.Single(entry => entry.Code == "Fps50").MplsFrameRateCode;
        vm.SetFrameOptions(frameRateIndex: targetIndex, roundFrames: true);
        await vm.RefreshCommand.ExecuteAsync();
        await vm.ChangeFpsCommand.ExecuteAsync();

        Assert.Equal("00:00:10.000", vm.Rows[0].TimeText);
        await vm.ApplyContentPreviewCommand.ExecuteAsync();

        Assert.Equal("00:00:04.800", vm.Rows[0].TimeText);
        Assert.Contains(log.Entries, static entry =>
            entry.Event.Name == "Edit.ConvertFps"
            && entry.Properties is not null
            && entry.Message.StartsWith("Convert to current FPS:", StringComparison.Ordinal)
            && entry.Properties.Any(static p => p.Name == "SourceFps" && p.Value.ToDisplayString() == "24")
            && entry.Properties.Any(static p => p.Name == "TargetFps" && p.Value.ToDisplayString() == "50"));
    }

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

    [Fact]
    public async Task ShortcutsRouteToCommandsAndClipSelection()
    {
        var load = new FakeLoadService(ImportResult("movie.mpls", Info(ChapterImportFormat.Mpls, "00001", new Chapter(1, TimeSpan.Zero, "A")), Info(ChapterImportFormat.Mpls, "00002", new Chapter(1, TimeSpan.FromSeconds(1), "B"))));
        var save = new FakeSaveService();
        var vm = CreateViewModel(load, save);
        await vm.LoadCommand.ExecuteAsync("movie.mpls");
        var router = new ShortcutRouter(vm);

        await router.RouteAsync("Ctrl+S");

        Assert.Equal(0, vm.SelectedClipIndex);
        Assert.NotNull(save.LastOptions);
    }

    [Fact]
    public async Task MacOpenAndSaveAliasesRouteThroughTheActiveShortcutMapping()
    {
        var load = new FakeLoadService(ImportResult("movie.txt", Info(ChapterImportFormat.Ogm, "movie.txt", new Chapter(1, TimeSpan.Zero, "A"))));
        var save = new FakeSaveService();
        var vm = CreateViewModel(load, save);
        var loadedPath = string.Empty;
        var router = new ShortcutRouter(vm, load: () =>
        {
            loadedPath = "opened.txt";
            return ValueTask.CompletedTask;
        });

        await router.RouteAsync("Meta+O");
        await vm.LoadCommand.ExecuteAsync("movie.txt");
        await router.RouteAsync("Meta+S");

        Assert.Equal("opened.txt", loadedPath);
        Assert.NotNull(save.LastOptions);
    }

    [Fact]
    public async Task GridCommandsEditDeleteInsertAndRefreshRows()
    {
        var vm = CreateViewModel();
        await vm.LoadCommand.ExecuteAsync("movie.txt");

        await vm.EditNameCommand.ExecuteAsync(new ChapterCellEdit(0, "Renamed"));
        await vm.InsertCommand.ExecuteAsync(1);
        await vm.DeleteCommand.ExecuteAsync(new HashSet<int> { 1 });

        Assert.Equal("Renamed", vm.Rows[0].Name);
        Assert.Single(vm.Rows);
    }

    [Fact]
    public async Task AuxiliaryWindowCommandsUseWindowService()
    {
        var windows = new FakeWindowService();
        var vm = CreateViewModel(windowService: windows);

        await vm.LoadCommand.ExecuteAsync("movie.txt");
        await vm.PreviewCommand.ExecuteAsync();
        await vm.LogCommand.ExecuteAsync();

        Assert.Equal(["preview", "log"], windows.Opened);
    }

    [Fact]
    public async Task PreviewAndStructuredLogUseCurrentChapterState()
    {
        var log = new ApplicationLogPanelProvider();
        var vm = CreateViewModel(logService: log);

        await vm.LoadCommand.ExecuteAsync("movie.txt");
        vm.SaveFormat = ChapterExportFormat.Txt;

        Assert.Contains("CHAPTER01=", vm.BuildPreview(), StringComparison.Ordinal);
        Assert.Contains(log.Entries, entry =>
            entry is { Level: LogLevel.Information } &&
            entry.Message.StartsWith("Loading source: path='", StringComparison.Ordinal) &&
            string.Equals(entry.Category, typeof(MainWindowViewModel).FullName, StringComparison.Ordinal));
    }

    [Fact]
    public async Task PreviewCommandRequiresLoadedChapterState()
    {
        var windows = new FakeWindowService();
        var vm = CreateViewModel(windowService: windows);

        Assert.False(vm.PreviewCommand.CanExecute());
        await vm.PreviewCommand.ExecuteAsync();
        Assert.Empty(windows.Opened);

        await vm.LoadCommand.ExecuteAsync("movie.txt");

        Assert.True(vm.PreviewCommand.CanExecute());
        await vm.PreviewCommand.ExecuteAsync();
        Assert.Equal(["preview"], windows.Opened);
    }

    [Fact]
    public async Task OpenRelatedMediaUsesShellServiceWhenReferenceExists()
    {
        var root = Path.Combine(Path.GetTempPath(), "ChapterTool.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var media = Path.Combine(root, "movie.m2ts");
        await File.WriteAllBytesAsync(media, [0]);
        var shell = new FakeShellService();
        var info = Info(ChapterImportFormat.Mpls, "movie.m2ts", new Chapter(1, TimeSpan.Zero, "A"));
        var entry = new ChapterImportEntry("clip-0", "movie.m2ts", info, ReferencedMediaFiles: [new ReferencedMediaFile("movie.m2ts", "movie.m2ts")]);
        var load = new FakeLoadService(new ChapterImportResult(true, [new ChapterImportSource(Path.Combine(root, "movie.mpls"), [entry])], []));
        var vm = CreateViewModel(load, shellService: shell);

        try
        {
            await vm.LoadCommand.ExecuteAsync(Path.Combine(root, "movie.mpls"));
            await vm.OpenRelatedMediaCommand.ExecuteAsync();

            Assert.Equal(media, shell.Opened.Single());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ZonesAndForwardShiftUseEditingServices()
    {
        var vm = CreateViewModel();
        await vm.LoadCommand.ExecuteAsync("movie.txt");
        await vm.InsertCommand.ExecuteAsync(1);
        await vm.EditTimeCommand.ExecuteAsync(new ChapterCellEdit(1, "00:00:10.000"));
        vm.UpdateSelectedRows(new HashSet<int> { 0 });

        var zones = vm.CreateZonesText();
        await vm.ToolSession.ChapterEdit.ShiftFramesForwardAsync(24);

        Assert.StartsWith("--zones ", zones, StringComparison.Ordinal);
        Assert.Equal(2, vm.Rows.Count);
        Assert.Equal("00:00:00.000", vm.Rows[0].TimeText);
        Assert.Equal("00:00:10.000", vm.Rows[1].TimeText);
        Assert.Contains("negative", vm.StatusText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SaveCommandUsesConfiguredSaveDirectoryWhenSet()
    {
        var configured = Path.GetFullPath("configured-out");
        var store = new FakeSettingsStore(new AppSettings(SavingPath: configured, Language: "en-US"));
        var save = new FakeSaveService();
        var vm = CreateViewModel(saveService: save, settingsStore: store);

        await vm.LoadSettingsAsync(TestContext.Current.CancellationToken);
        await vm.LoadCommand.ExecuteAsync("movie.txt");
        await vm.SaveCommand.ExecuteAsync();

        Assert.Equal(configured, save.LastDirectory);
        Assert.Equal(configured, vm.SaveDirectory);
        Assert.Equal(configured, store.Current.Application.SavingPath);
    }

    [Fact]
    public async Task SaveCommandFallsBackToSourceDirectoryWhenSaveDirectoryUnset()
    {
        var save = new FakeSaveService();
        var vm = CreateViewModel(saveService: save);
        var sourcePath = Path.GetFullPath(Path.Combine("source-dir", "movie.txt"));

        await vm.LoadCommand.ExecuteAsync(sourcePath);
        await vm.SaveCommand.ExecuteAsync();

        Assert.Equal(Path.GetDirectoryName(sourcePath), save.LastDirectory);
        Assert.Null(vm.SaveDirectory);
    }

    [Fact]
    public async Task BrowserDownloadModeDoesNotResolveConfiguredOrSourceDirectories()
    {
        var configured = Path.GetFullPath("configured-out");
        var sourcePath = Path.GetFullPath(Path.Combine("source-dir", "movie.txt"));
        var save = new FakeSaveService();
        var capabilities = new RuntimeCapabilities(
            RuntimeSourceMode.LocalPath,
            RuntimeOutputMode.BrowserDownload,
            RuntimeSecondarySurfaceMode.InView,
            CanReadClipboard: false,
            CanWriteClipboard: false,
            CanConfigureExternalTools: false,
            CanRunExternalProcesses: false,
            CanOpenLocalPaths: false);
        var vm = CreateViewModel(saveService: save, capabilities: capabilities);
        vm.SaveDirectory = configured;

        await vm.LoadCommand.ExecuteAsync(sourcePath);
        await vm.SaveCommand.ExecuteAsync();

        Assert.Empty(vm.EffectiveSaveDirectoryDisplay);
        Assert.Null(save.LastDirectory);
        Assert.Equal(configured, vm.SaveDirectory);

        var sourceOnlySave = new FakeSaveService();
        var sourceOnlyVm = CreateViewModel(saveService: sourceOnlySave, capabilities: capabilities);
        await sourceOnlyVm.LoadCommand.ExecuteAsync(sourcePath);
        await sourceOnlyVm.SaveCommand.ExecuteAsync();

        Assert.Empty(sourceOnlyVm.EffectiveSaveDirectoryDisplay);
        Assert.Null(sourceOnlySave.LastDirectory);
    }

    [Fact]
    public async Task ExplicitSaveDirectoryDoesNotMutateConfiguredSaveDirectory()
    {
        var configured = Path.GetFullPath("out");
        var store = new FakeSettingsStore(new AppSettings(SavingPath: configured, Language: "en-US"));
        var save = new FakeSaveService();
        var vm = CreateViewModel(saveService: save, settingsStore: store);

        await vm.LoadSettingsAsync(TestContext.Current.CancellationToken);
        await vm.LoadCommand.ExecuteAsync("movie.txt");
        await vm.SaveCommand.ExecuteAsync("new-out");

        Assert.Equal(Path.GetFullPath("new-out"), save.LastDirectory);
        Assert.Equal(configured, vm.SaveDirectory);
        Assert.Equal(configured, store.Current.Application.SavingPath);
    }

    [Fact]
    public async Task FailedExplicitSaveDirectoryDoesNotMutateConfiguredSaveDirectory()
    {
        var configured = Path.GetFullPath("out");
        var store = new FakeSettingsStore(new AppSettings(SavingPath: configured, Language: "en-US"));
        var save = new FakeSaveService { Result = new ChapterExportResult(false, string.Empty, string.Empty, []) };
        var vm = CreateViewModel(saveService: save, settingsStore: store);

        await vm.LoadSettingsAsync(TestContext.Current.CancellationToken);
        await vm.LoadCommand.ExecuteAsync("movie.txt");
        await vm.SaveCommand.ExecuteAsync("bad-out");

        Assert.Equal(Path.GetFullPath("bad-out"), save.LastDirectory);
        Assert.Equal(configured, store.Current.Application.SavingPath);
        Assert.Equal(configured, vm.SaveDirectory);
    }

    [Fact]
    public async Task SaveStatusPrefersSavedDiagnosticPath()
    {
        var directory = Path.Combine(Path.GetTempPath(), "ChapterTool.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var save = new FakeSaveService
        {
            Result = new ChapterExportResult(
                true,
                "ok",
                ".txt",
                [
                    new ChapterDiagnostic(DiagnosticSeverity.Info, ChapterDiagnosticCode.OrderShiftNormalized, "shifted"),
                    new ChapterDiagnostic(
                        DiagnosticSeverity.Info,
                        ChapterDiagnosticCode.Saved,
                        Path.Combine(directory, "movie.txt"),
                        Arguments: new Dictionary<string, object?> { ["path"] = Path.Combine(directory, "movie.txt") })
                ])
        };
        var vm = CreateViewModel(saveService: save);
        await vm.LoadCommand.ExecuteAsync(Path.Combine(directory, "movie.txt"));
        await vm.SaveCommand.ExecuteAsync();

        Assert.Contains(Path.Combine(directory, "movie.txt"), vm.StatusText, StringComparison.Ordinal);
        Directory.Delete(directory, recursive: true);
    }

    [Fact]
    public async Task UiLanguagePersistsThroughSettingsStore()
    {
        var store = new FakeSettingsStore(new AppSettings(Language: string.Empty));
        var vm = CreateViewModel(settingsStore: store);

        await vm.ToolSession.Preferences.SaveUiLanguageAsync("en-US", TestContext.Current.CancellationToken);

        Assert.Equal("en-US", vm.UiLanguage);
        Assert.Equal("en-US", store.Current.Application.Language);
    }

    [Fact]
    public async Task BlankUiLanguageFallsBackToSimplifiedChinese()
    {
        var store = new FakeSettingsStore(new AppSettings(Language: string.Empty));
        var localizer = new AppLocalizationManager("en-US");
        var vm = CreateViewModel(settingsStore: store, localizer: localizer);

        await vm.LoadSettingsAsync(TestContext.Current.CancellationToken);

        Assert.Equal("zh-CN", vm.UiLanguage);
        Assert.Equal("zh-CN", localizer.CurrentCultureName);
    }

    [Fact]
    public async Task LocalizedStatusRefreshesAfterLanguageSwitch()
    {
        var localizer = new AppLocalizationManager("en-US");
        var vm = CreateViewModel(localizer: localizer);

        await vm.LoadCommand.ExecuteAsync("movie.txt");

        Assert.Equal("Loaded 1 chapter", vm.StatusText);
        localizer.SetCulture("ja-JP");

        Assert.Equal("1 個のチャプターを読み込みました", vm.StatusText);
    }

    [Fact]
    public void InitialStatusRefreshesAfterLanguageSwitch()
    {
        var localizer = new AppLocalizationManager("en-US");
        var vm = CreateViewModel(localizer: localizer);

        Assert.Equal("Ready", vm.StatusText);

        localizer.SetCulture("zh-CN");

        Assert.Equal("就绪", vm.StatusText);
    }

    [Fact]
    public void UnconfiguredOutputDirectoryIsDisplayedAsEmpty()
    {
        var vm = CreateViewModel();

        Assert.Empty(vm.EffectiveSaveDirectoryDisplay);
    }

    [Fact]
    public async Task DiagnosticLogsCaptureSeverityAndStructuredState()
    {
        var diagnostic = new ChapterDiagnostic(DiagnosticSeverity.Warning, ChapterDiagnosticCode.PartialParse, "stopped", "line 5", "tail");
        var log = new ApplicationLogPanelProvider();
        var vm = CreateViewModel(new FakeLoadService(ImportResult("movie.txt", Info(ChapterImportFormat.Ogm, "movie.txt", new Chapter(1, TimeSpan.Zero, "Intro"))) with
        {
            Diagnostics = [diagnostic]
        }), logService: log);

        await vm.LoadCommand.ExecuteAsync("movie.txt");

        var entry = Assert.Single(log.Entries, static item =>
            item.Event.Name == "Load.Diagnostic" && item.Message.StartsWith("Load diagnostic:", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains(entry.Properties!, static p => p.Name == "code" && p.Value.ToDisplayString() == "Parse.Partial");
        Assert.Equal("tail", entry.Detail);
    }

    [Fact]
    public async Task LoadLuaExpressionScriptAsyncReportsCompileDiagnosticToLog()
    {
        var log = new ApplicationLogPanelProvider();
        var vm = CreateViewModel(logService: log);
        vm.Expression = "t + 5";
        vm.ExpressionSourceName = "previous.lua";
        var scriptPath = Path.Combine(Path.GetTempPath(), $"chaptertool-{Guid.NewGuid():N}.lua");
        await File.WriteAllTextAsync(scriptPath, "return (");
        try
        {
            var diagnostic = await vm.ToolSession.Expression.LoadScriptAsync(
                new ChapterTextDocument(Path.GetFileName(scriptPath), await File.ReadAllBytesAsync(scriptPath)),
                CancellationToken.None);

            Assert.NotNull(diagnostic);
            Assert.Equal(ChapterDiagnosticCode.InvalidExpressionLuaCompile, diagnostic.Code);
            Assert.Equal("t + 5", vm.Expression);
            Assert.Equal("previous.lua", vm.ExpressionSourceName);
            Assert.Contains(log.Entries, static entry =>
                entry.Event.Name == "Lua expression script.Diagnostic"
                && entry.Message.StartsWith("Lua expression script diagnostic:", StringComparison.Ordinal)
                && entry.Properties is not null
                && entry.Properties.Any(static p => p.Name == "code" && p.Value.ToDisplayString() == "LuaExpression.CompileFailed"));
        }
        finally
        {
            File.Delete(scriptPath);
        }
    }

    private static async Task<(SessionHistoryNodeSnapshot Node, HistoryNodeDetails Details)> CurrentHistoryDetailsAsync(
        MainWindowViewModel viewModel)
    {
        var history = viewModel.ToolSession.History;
        var snapshot = Assert.IsType<SessionHistorySnapshot>(history.Snapshot);
        var node = Assert.Single(snapshot.Nodes, entry => entry.Id == snapshot.CursorId);
        var outcome = await history.InspectAsync(node.Id, TestContext.Current.CancellationToken);
        Assert.Equal(HistoryInspectionOutcomeKind.Available, outcome.Kind);
        Assert.NotNull(outcome.Details);
        return (node, outcome.Details!);
    }

    private static async Task<ChapterTextDocument> ReadTemplateDocumentAsync(string path) =>
        new(Path.GetFileName(path), await File.ReadAllBytesAsync(path));

    private static MainWindowViewModel CreateViewModel(
        IChapterLoadService? loadService = null,
        FakeSaveService? saveService = null,
        FakeWindowService? windowService = null,
        IApplicationLogService? logService = null,
        IShellService? shellService = null,
        ISettingsStore<ChapterToolSettings>? settingsStore = null,
        IAppLocalizer? localizer = null,
        IRuntimeCapabilities? capabilities = null)
    {
        logService ??= new ApplicationLogPanelProvider();
        var formatter = new ChapterTimeFormatter();
        var expressionEngine = new LuaExpressionScriptService();
        var effectiveLoadService = loadService ?? new FakeLoadService(ImportResult("movie.txt", Info(ChapterImportFormat.Ogm, "movie.txt", new Chapter(1, TimeSpan.Zero, "Intro"))));

        return new MainWindowViewModel(
            new DesktopChapterSourceLoader(effectiveLoadService),
            saveService ?? new FakeSaveService(),
            new ChapterEditingService(formatter),
            new ChapterSegmentService(),
            windowService ?? new FakeWindowService(),
            formatter,
            logService,
            TestApplicationLogger.Create<MainWindowViewModel>(logService),
            new FrameRateService(),
            localizer ?? new AppLocalizationManager("en-US"),
            expressionEngine,
            new ChapterExportService(formatter),
            shellService,
            settingsStore,
            capabilities: capabilities);
    }

    private static ChapterSet Info(ChapterImportFormat sourceType, string sourceName, params Chapter[] chapters) =>
        new(sourceName, sourceName, sourceType, FrameRateValue.Rational(24, 1), chapters.Last().StartTime, chapters);

    private static ChapterSet InfoWithDuration(ChapterImportFormat sourceType, string sourceName, TimeSpan duration, params Chapter[] chapters) =>
        new(sourceName, sourceName, sourceType, FrameRateValue.Rational(24, 1), duration, chapters);

    private static ChapterImportResult ImportResult(string path, params ChapterSet[] infos)
    {
        var entries = infos.Select((info, index) => new ChapterImportEntry($"entry-{index}", info.SourceName ?? info.Title, info)).ToArray();
        return new ChapterImportResult(true, [new ChapterImportSource(path, entries)], []);
    }

    private sealed class FakeLoadService(params ChapterImportResult[] results) : IChapterLoadService
    {
        private readonly Queue<ChapterImportResult> results = new(results);

        public Action<IChapterImportProgressReporter?>? OnLoad { get; init; }

        public ValueTask<ChapterImportResult> LoadAsync(string path, CancellationToken cancellationToken)
        {
            return LoadAsync(path, progress: null, cancellationToken);
        }

        public ValueTask<ChapterImportResult> LoadAsync(string path, IChapterImportProgressReporter? progress, CancellationToken cancellationToken)
        {
            if (results.Count == 0)
            {
                throw new InvalidOperationException("FakeLoadService has no more results queued.");
            }

            OnLoad?.Invoke(progress);
            var result = results.Count == 1 ? results.Peek() : results.Dequeue();
            return ValueTask.FromResult(result);
        }
    }

    private sealed class AsyncLoadService(ChapterImportResult result) : IChapterLoadService
    {
        public bool CompletedAfterAwait { get; private set; }

        public ValueTask<ChapterImportResult> LoadAsync(string path, CancellationToken cancellationToken)
        {
            return LoadAsync(path, progress: null, cancellationToken);
        }

        public async ValueTask<ChapterImportResult> LoadAsync(string path, IChapterImportProgressReporter? progress, CancellationToken cancellationToken)
        {
            await Task.Yield();
            progress?.Report(new ChapterImportProgress(ChapterImportProgressPhase.ParsingChapters, 0.25));
            CompletedAfterAwait = true;
            return result;
        }
    }

    private sealed class ControlledLoadService(IReadOnlyDictionary<string, ChapterImportResult> results) : IChapterLoadService
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, TaskCompletionSource> started = new(StringComparer.Ordinal);
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, TaskCompletionSource<ChapterImportResult>> completions = new(StringComparer.Ordinal);
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, IChapterImportProgressReporter?> progressReporters = new(StringComparer.Ordinal);

        public ValueTask<ChapterImportResult> LoadAsync(string path, CancellationToken cancellationToken)
        {
            return LoadAsync(path, progress: null, cancellationToken);
        }

        public async ValueTask<ChapterImportResult> LoadAsync(string path, IChapterImportProgressReporter? progress, CancellationToken cancellationToken)
        {
            var key = Key(path);
            var startedSource = SourceFor(started, key);
            var completion = CompletionFor(key);
            progressReporters[key] = progress;
            startedSource.TrySetResult();
            progress?.Report(new ChapterImportProgress(ChapterImportProgressPhase.ParsingChapters, 0.25));
            await using var registration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
            return await completion.Task;
        }

        public Task WaitForRequestAsync(string path) => SourceFor(started, Key(path)).Task;

        public void Complete(string path)
        {
            var key = Key(path);
            CompletionFor(key).TrySetResult(results[key]);
        }

        public void ReportProgress(string path, ChapterImportProgress progress)
        {
            var key = Key(path);
            if (!progressReporters.TryGetValue(key, out var reporter) || reporter is null)
            {
                throw new InvalidOperationException($"No progress reporter captured for '{path}'.");
            }

            reporter.Report(progress);
        }

        private TaskCompletionSource<ChapterImportResult> CompletionFor(string path) =>
            completions.GetOrAdd(path, static _ => new TaskCompletionSource<ChapterImportResult>(TaskCreationOptions.RunContinuationsAsynchronously));

        private static string Key(string path) => Path.GetFileName(path);

        private static TaskCompletionSource SourceFor(
            System.Collections.Concurrent.ConcurrentDictionary<string, TaskCompletionSource> sources,
            string path) =>
            sources.GetOrAdd(path, static _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
    }

    private sealed class FakeSaveService : IChapterSaveService
    {
        public ChapterSet? LastInfo { get; private set; }

        public ChapterSerializationOptions? LastOptions { get; private set; }

        public string? LastDirectory { get; private set; }

        public ChapterExportResult Result { get; init; } = new(true, "ok", ".txt", []);

        public ValueTask<ChapterExportResult> SaveAsync(ChapterSet info, ChapterSerializationOptions options, string? directory, CancellationToken cancellationToken, string? sourcePath = null)
        {
            LastInfo = info;
            LastOptions = options;
            LastDirectory = directory;
            return ValueTask.FromResult(Result);
        }
    }

    private sealed class FakeWindowService : IAuxiliaryToolHost
    {
        public List<string> Opened { get; } = [];

        public ValueTask<AuxiliaryToolResult> OpenAsync(ToolId toolId, AuxiliaryToolRequest request, CancellationToken cancellationToken)
        {
            Opened.Add(toolId.Value);
            return ValueTask.FromResult(new AuxiliaryToolResult(AuxiliaryToolResultKind.Opened, toolId));
        }

        public ValueTask<AuxiliaryToolResult> CloseAsync(ToolId toolId, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new AuxiliaryToolResult(AuxiliaryToolResultKind.Closed, toolId));

        public void Dispose()
        {
        }
    }

    private sealed class FakeShellService : IShellService
    {
        public List<string> Opened { get; } = [];

        public List<string> RevealedInFolder { get; } = [];

        public List<string> TerminalsOpened { get; } = [];

        public ValueTask OpenAsync(string target, CancellationToken cancellationToken)
        {
            Opened.Add(target);
            return ValueTask.CompletedTask;
        }

        public ValueTask RevealInFolderAsync(string filePath, CancellationToken cancellationToken)
        {
            RevealedInFolder.Add(filePath);
            return ValueTask.CompletedTask;
        }

        public ValueTask OpenTerminalAsync(string directoryPath, CancellationToken cancellationToken)
        {
            TerminalsOpened.Add(directoryPath);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeSettingsStore(AppSettings initial) : ISettingsStore<ChapterToolSettings>
    {
        public ChapterToolSettings Current { get; set; } = new() { Application = initial };

        public ValueTask<ChapterToolSettings> LoadAsync(CancellationToken cancellationToken) => ValueTask.FromResult(Current);

        public ValueTask SaveAsync(ChapterToolSettings settings, CancellationToken cancellationToken)
        {
            Current = settings;
            return ValueTask.CompletedTask;
        }

        public ValueTask UpdateAsync(
            Func<ChapterToolSettings, ChapterToolSettings> update,
            CancellationToken cancellationToken)
        {
            Current = update(Current);
            return ValueTask.CompletedTask;
        }
    }
}
