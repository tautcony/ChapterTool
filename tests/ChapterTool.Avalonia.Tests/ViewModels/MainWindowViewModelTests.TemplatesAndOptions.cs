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
}
