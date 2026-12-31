using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Avalonia.UI.Views.Controls;
using ChapterTool.Core.Importing;
using ChapterTool.Core.Importing.Disc;
using ChapterTool.Core.Importing.Text;
using ChapterTool.Core.Models;
using ChapterTool.Core.Transform;

namespace ChapterTool.Avalonia.Headless.Tests.Headless;

[Collection(AvaloniaHeadlessTestCollection.Name)]
public sealed partial class MainWindowHeadlessTests
{
    [AvaloniaFact]
    public async Task Inline_candidate_keeps_original_rows_selection_and_workspace_bounds()
    {
        var chapterNames = Enumerable.Range(1, 1000).Select(index => $"Chapter {index:D4} · {new string('x', 80)}").ToArray();
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.txt",
            MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Ogm, "movie.txt", chapterNames)));
        await host.LoadAsync("movie.txt");
        var grid = host.RequiredControl<DataGrid>("ChapterGrid");
        var workspace = host.RequiredControl<Grid>("ChapterWorkspaceGrid");
        var viewportSizes = new (double Width, double Height)[]
        {
            (760, 600),
            (1280, 800),
            (760, 520),
            (860, 600),
            (861, 600)
        };
        host.SelectRows(0, 999);
        Assert.Equal(host.Localizer.GetString("Grid.Time"), grid.Columns[1].Header);
        var selectedRows = host.ViewModel.SelectedRowCount;
        var rows = host.ViewModel.Rows.ToArray();
        var chapterIds = rows.Select(row => row.ChapterId).ToArray();
        Assert.Equal(1000, chapterIds.Distinct().Count());
        Assert.All(rows, row =>
        {
            Assert.False(row.HasPreviewTimeChange);
            Assert.False(row.HasPreviewNameChange);
            Assert.False(row.HasPreviewNumberChange);
            Assert.False(row.HasPreviewFramesChange);
        });
        var originalBounds = new Dictionary<(double Width, double Height), (double GridHeight, double WorkspaceHeight)>();
        host.Localizer.SetCulture("zh-CN");
        var chineseBounds = new Dictionary<(double Width, double Height), (double GridHeight, double WorkspaceHeight)>();
        foreach (var size in viewportSizes)
        {
            await host.LayoutAsync(size.Width, size.Height);
            chineseBounds[size] = (grid.Bounds.Height, workspace.Bounds.Height);
        }

        host.Localizer.SetCulture("en-US");
        foreach (var size in viewportSizes)
        {
            await host.LayoutAsync(size.Width, size.Height);
            originalBounds[size] = (grid.Bounds.Height, workspace.Bounds.Height);
        }

        host.ViewModel.Expression = "t + 1";
        Assert.True(host.ViewModel.IsContentPreviewPending);
        Assert.False(host.ViewModel.IsInlineCandidateVisible);
        foreach (var (width, height) in viewportSizes)
        {
            await host.LayoutAsync(width, height);
            var baseline = originalBounds[(width, height)];
            Assert.InRange(Math.Abs(grid.Bounds.Height - baseline.GridHeight), 0, 1);
            Assert.InRange(Math.Abs(workspace.Bounds.Height - baseline.WorkspaceHeight), 0, 1);
        }

        host.ViewModel.RefreshExpressionPreviewNow();
        Assert.True(host.ViewModel.CanApplyContentPreview);
        Assert.True(host.ViewModel.IsInlineCandidateVisible);
        Assert.Equal(host.Localizer.GetString("Grid.Time"), grid.Columns[1].Header);
        Assert.Null(host.Window.FindControl<Control>("ContentPreviewSummary"));
        Assert.Null(host.Window.FindControl<Control>("ContentPreviewDetailsButton"));
        Assert.True(host.RequiredControl<Button>("ApplyContentPreviewButton").IsEnabled);
        Assert.True(grid.IsReadOnly);
        Assert.False(host.ViewModel.CanEditRows);
        Assert.Equal("00:00:00.000", rows[0].TimeText);
        Assert.Equal("00:00:01.000", rows[0].PreviewTimeText);
        Assert.Contains("00:00:00.000", rows[0].PreviewTimeAccessibleName, StringComparison.Ordinal);
        Assert.Contains("00:00:01.000", rows[0].PreviewTimeAccessibleName, StringComparison.Ordinal);
        Assert.Contains(grid.GetVisualDescendants(), control => control.GetType().Name == "Icon" && control.IsVisible);
        var accessibleTimePreview = grid.GetVisualDescendants().OfType<StackPanel>().First(panel => panel.IsVisible
            && panel.GetVisualDescendants().OfType<TextBlock>().Any(block => block.Text == rows[0].PreviewTimeText));
        Assert.Equal(rows[0].PreviewTimeAccessibleName, AutomationProperties.GetName(accessibleTimePreview));
        Assert.False(rows[0].HasPreviewNameChange);
        Assert.Equal("Chapter 0001 · " + new string('x', 80), rows[0].Name);
        Assert.Equal(chapterIds, [.. host.ViewModel.Rows.Select(row => row.ChapterId)]);

        var nameColumn = Assert.Single(grid.Columns, column => column.Tag?.ToString() == UI.ViewModels.ChapterGridColumnIds.Name);
        grid.SelectedItem = rows[^1];
        grid.ScrollIntoView(rows[^1], nameColumn);
        Assert.Same(rows[^1], grid.SelectedItem);
        Assert.Equal("Chapter 1000 · " + new string('x', 80), rows[^1].Name);
        Assert.True(rows[^1].HasPreviewTimeChange);

        var verificationSizes = new (double Width, double Height)[]
        {
            (760, 600),
            (1280, 800),
            (760, 520),
            (860, 600),
            (861, 600)
        };
        foreach (var (width, height) in verificationSizes)
        {
            await host.LayoutAsync(width, height);
            Assert.Single(host.RequiredControl<Grid>("ChapterWorkspaceGrid").RowDefinitions);
            var baseline = originalBounds[(width, height)];
            Assert.InRange(Math.Abs(grid.Bounds.Height - baseline.GridHeight), 0, 1);
            Assert.InRange(Math.Abs(workspace.Bounds.Height - baseline.WorkspaceHeight), 0, 1);
            Assert.Equal(selectedRows, host.ViewModel.SelectedRowCount);
            Assert.Equal("t + 1", host.ViewModel.Expression);
            Assert.Equal(width <= 860, rows[0].IsNarrowPreviewLayout);
        }

        var englishCandidate = host.ViewModel.ExpressionPreviewText;
        foreach (var width in new[] { 860d, 861d, 1280d, 760d })
        {
            await host.LayoutAsync(width, Math.Abs(width - 760) < 1e-5 ? 520 : 600);
            Assert.Equal(englishCandidate, host.ViewModel.ExpressionPreviewText);
            Assert.True(host.RequiredControl<Button>("ApplyContentPreviewButton").IsEnabled);
            Assert.True(host.RequiredControl<Button>("CancelContentPreviewButton").IsVisible);
            Assert.Equal(selectedRows, host.ViewModel.SelectedRowCount);
            Assert.Equal("t + 1", host.ViewModel.Expression);
        }
        Assert.DoesNotContain("Chapter 1000", host.ViewModel.ExpressionPreviewText, StringComparison.Ordinal);

        host.Localizer.SetCulture("zh-CN");
        host.ViewModel.RefreshExpressionPreviewNow();
        foreach (var (width, height) in verificationSizes)
        {
            await host.LayoutAsync(width, height);
            Assert.Single(host.RequiredControl<Grid>("ChapterWorkspaceGrid").RowDefinitions);
            var baseline = chineseBounds[(width, height)];
            Assert.InRange(Math.Abs(grid.Bounds.Height - baseline.GridHeight), 0, 1);
            Assert.InRange(Math.Abs(workspace.Bounds.Height - baseline.WorkspaceHeight), 0, 1);
            Assert.Equal(selectedRows, host.ViewModel.SelectedRowCount);
            Assert.Equal("t + 1", host.ViewModel.Expression);
        }

        host.ViewModel.Expression = "t * 1";
        host.ViewModel.RefreshExpressionPreviewNow();
        if (host.ViewModel.CanApplyContentPreview)
        {
            Assert.DoesNotContain(rows, row => row.HasPreviewFramesChange);
            await host.MainView.ApplyContentPreviewCommand.ExecuteAsync();
            rows = [.. host.ViewModel.Rows];
        }

        host.ViewModel.Expression = "t * 1";
        host.ViewModel.RefreshExpressionPreviewNow();
        Assert.False(host.ViewModel.CanApplyContentPreview, host.ViewModel.ExpressionPreviewText);
        Assert.False(host.ViewModel.IsInlineCandidateVisible);
        Assert.False(rows[0].HasPreviewTimeChange);
        foreach (var (width, height) in viewportSizes)
        {
            await host.LayoutAsync(width, height);
            var baseline = chineseBounds[(width, height)];
            Assert.InRange(Math.Abs(grid.Bounds.Height - baseline.GridHeight), 0, 1);
            Assert.InRange(Math.Abs(workspace.Bounds.Height - baseline.WorkspaceHeight), 0, 1);
        }

        host.ViewModel.Expression = "t + (";
        host.ViewModel.RefreshExpressionPreviewNow();
        Assert.False(host.ViewModel.CanApplyContentPreview);
        Assert.False(host.ViewModel.IsInlineCandidateVisible);
        Assert.False(rows[0].HasPreviewTimeChange);
        foreach (var (width, height) in viewportSizes)
        {
            await host.LayoutAsync(width, height);
            var baseline = chineseBounds[(width, height)];
            Assert.InRange(Math.Abs(grid.Bounds.Height - baseline.GridHeight), 0, 1);
            Assert.InRange(Math.Abs(workspace.Bounds.Height - baseline.WorkspaceHeight), 0, 1);
        }

        await host.LayoutAsync(width: 760, height: 520);

        var historyButton = host.RequiredControl<Button>("HistoryButton");

        Assert.Single(workspace.RowDefinitions);
        Assert.True(grid.Bounds.Height >= workspace.Bounds.Height - 1);
        Assert.Null(host.Window.FindControl<Control>("ContentPreviewRegion"));
        Assert.Null(host.Window.FindControl<Control>("SessionHistoryPanel"));
        Assert.True(historyButton.IsEnabled);
        grid.SelectedItem = rows[^1];
        grid.ScrollIntoView(rows[^1], nameColumn);
        Assert.Same(rows[^1], grid.SelectedItem);
        Assert.Equal("Chapter 1000 · " + new string('x', 80), rows[^1].Name);
        Assert.False(rows[^1].HasPreviewTimeChange);
        grid.ScrollIntoView(rows[0], nameColumn);
        await host.LayoutAsync(width: 760, height: 520);
        Assert.Null(host.Window.FindControl<Control>("ContentPreviewDetailsButton"));
    }

    [AvaloniaFact]
    public async Task Visible_display_frames_survive_preview_even_when_source_frame_information_is_missing()
    {
        var info = new ChapterSet(
            "movie.txt",
            "movie.txt",
            ChapterImportFormat.Ogm,
            FrameRateValue.Approximate(24000m / 1001m),
            TimeSpan.Zero,
            [
                new Chapter(1, TimeSpan.Zero, "Opening"),
                new Chapter(2, TimeSpan.FromMilliseconds(348557), "Next")
            ]);
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.txt",
            new ChapterImportEntry("movie.txt", "movie.txt", info)));
        await host.LoadAsync("movie.txt");
        host.ViewModel.SetFrameOptions(frameRateIndex: 1, roundFrames: true);
        host.ViewModel.RefreshRowsFromPort();
        var rows = host.ViewModel.Rows.ToArray();

        Assert.Equal("0", rows[0].FramesInfo);
        Assert.Equal("8357", rows[1].FramesInfo);
        host.ViewModel.Expression = "t + 1";
        host.ViewModel.RefreshExpressionPreviewNow();
        await host.LayoutAsync(1280, 800);

        Assert.True(host.ViewModel.CanApplyContentPreview);
        Assert.Equal("0", rows[0].PreviewBeforeFrames);
        Assert.Equal("24", rows[0].PreviewFrames);
        Assert.Equal("8357", rows[1].PreviewBeforeFrames);
        Assert.Equal("8381", rows[1].PreviewFrames);
        Assert.Equal(24000m / 1001m, rows[1].PreviewBeforeFramesPerSecond);
        Assert.True(rows[1].PreviewComparison?.BeforeFrames?.IsMissing);
    }

    [AvaloniaFact]
    public async Task Inline_frame_preview_uses_visible_and_candidate_accuracy_colors()
    {
        var info = new ChapterSet(
            "movie.txt",
            "movie.txt",
            ChapterImportFormat.Ogm,
            FrameRateValue.Approximate(24000m / 1001m),
            TimeSpan.Zero,
            [
                new Chapter(1, TimeSpan.Zero, "Accurate before"),
                new Chapter(2, TimeSpan.FromMilliseconds(1), "Inexact before"),
                new Chapter(3, TimeSpan.FromMilliseconds(348557), "Visible frame value")
            ]);
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.txt",
            new ChapterImportEntry("movie.txt", "movie.txt", info)));
        var application = Application.Current!;
        var themeKeys = new[]
        {
            ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameNeutralBrushKey,
            ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameAccurateBrushKey,
            ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameInexactBrushKey
        };
        var originalResources = themeKeys.ToDictionary(key => key, key => application.Resources[key]);
        var originalThemeVariant = application.RequestedThemeVariant;
        try
        {
            await host.LoadAsync("movie.txt");
            host.ViewModel.FrameAccuracyTolerance = 0.01m;
            host.ViewModel.SetFrameOptions(frameRateIndex: 1, roundFrames: true);
            host.ViewModel.RefreshRowsFromPort();
            var rows = host.ViewModel.Rows.ToArray();
            Assert.All(rows, row => Assert.True(row.PreviewComparison is null));
            var sourceChapters = Assert.Single(host.ViewModel.Workspace.ContentSession!.Snapshot.Document.Tracks).Chapters;
            Assert.All(sourceChapters, chapter => Assert.True(string.IsNullOrEmpty(chapter.FramesInfo)));
            Assert.All(sourceChapters, chapter => Assert.Equal(FrameAccuracy.Neutral, chapter.FrameAccuracy));
            var chapterIds = rows.Select(row => row.ChapterId!.Value).ToArray();

            host.ViewModel.Expression = "t + 1";
            host.ViewModel.RefreshExpressionPreviewNow();
            await host.LayoutAsync(1280, 800);
            AssertWideTimeAndFramePreviewGroups(host, rows[0]);

            Assert.Equal(FrameAccuracy.Accurate, rows[0].Chapter.FrameAccuracy);
            Assert.Equal(FrameAccuracy.Inexact, rows[1].Chapter.FrameAccuracy);
            Assert.Equal(FrameAccuracy.Neutral, rows[0].PreviewComparison?.BeforeFrames?.Accuracy);
            Assert.Equal(FrameAccuracy.Accurate, rows[0].PreviewBeforeFrameAccuracy);
            Assert.Equal(FrameAccuracy.Inexact, rows[0].PreviewCandidateFrameAccuracy);
            Assert.Equal(FrameAccuracy.Inexact, rows[1].PreviewBeforeFrameAccuracy);
            Assert.Equal(FrameAccuracy.Accurate, rows[1].PreviewCandidateFrameAccuracy);
            Assert.Equal("8357", rows[2].PreviewBeforeFrames);
            Assert.Equal(FrameAccuracy.Inexact, rows[2].PreviewBeforeFrameAccuracy);

            var themeService = new ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService();
            foreach (var theme in new[] { "default", "ayu-dark" })
            {
                themeService.Apply(theme == "default"
                    ? Contracts.Configuration.ThemeSettings.Default
                    : new Contracts.Configuration.ThemeSettings(theme));
                await host.LayoutAsync(1280, 800);
                if (theme == "default")
                {
                    MainWindowHeadlessTestHost.CaptureRenderedFrame(host.Window,
                        "artifacts/compact-content-preview-review/time-frame-alignment-wide.png");
                }

                AssertFramePreviewColor(host, rows[0], rows[0].PreviewBeforeFrames,
                    ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameAccurateBrushKey);
                AssertFramePreviewColor(host, rows[0], rows[0].PreviewFrames,
                    ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameInexactBrushKey);
                AssertFramePreviewColor(host, rows[1], rows[1].PreviewBeforeFrames,
                    ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameInexactBrushKey);
                AssertFramePreviewColor(host, rows[1], rows[1].PreviewFrames,
                    ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameAccurateBrushKey);
                AssertFramePreviewColor(host, rows[2], rows[2].PreviewBeforeFrames,
                    ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameInexactBrushKey);
            }

            await host.LayoutAsync(760, 520);
            AssertTimeAndFramePreviewRowsAligned(host, rows[0]);
            MainWindowHeadlessTestHost.CaptureRenderedFrame(host.Window,
                "artifacts/compact-content-preview-review/time-frame-alignment-narrow.png");
            AssertFramePreviewColor(host, rows[0], rows[0].PreviewBeforeFrames,
                ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameAccurateBrushKey);
            AssertFramePreviewColor(host, rows[0], rows[0].PreviewFrames,
                ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameInexactBrushKey);
            await host.LayoutAsync(1280, 800);
            await host.ViewModel.ApplyContentPreviewCommand.ExecuteAsync();
            await host.LayoutAsync(1280, 800);
            var appliedRows = host.ViewModel.Rows.ToDictionary(row => row.ChapterId!.Value);
            var appliedRow0 = appliedRows[chapterIds[0]];
            var appliedRow1 = appliedRows[chapterIds[1]];
            Assert.False(appliedRow0.HasPreviewFramesChange);
            Assert.False(appliedRow1.HasPreviewFramesChange);
            AssertNormalFrameColor(host, appliedRow0, appliedRow0.FramesInfo,
                ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameInexactBrushKey);
            AssertNormalFrameColor(host, appliedRow1, appliedRow1.FramesInfo,
                ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameAccurateBrushKey);
        }
        finally
        {
            foreach (var (key, value) in originalResources)
            {
                application.Resources[key] = value;
            }

            application.RequestedThemeVariant = originalThemeVariant;
        }
    }

    [AvaloniaFact]
    public async Task Neutral_inline_frame_values_keep_neutral_colors_and_discard_restores_rows()
    {
        var application = Application.Current!;
        var themeKeys = new[]
        {
            ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameNeutralBrushKey,
            ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameAccurateBrushKey,
            ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameInexactBrushKey
        };
        var originalResources = themeKeys.ToDictionary(key => key, key => application.Resources[key]);
        var originalThemeVariant = application.RequestedThemeVariant;
        var themeService = new ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService();
        try
        {
            themeService.Apply(Contracts.Configuration.ThemeSettings.Default);
            using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
                "movie.txt",
                MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Ogm, "movie.txt", "Opening", "Next")));
            await host.LoadAsync("movie.txt");
            host.ViewModel.SetFrameOptions(frameRateIndex: 1, roundFrames: false);
            host.ViewModel.RefreshRowsFromPort();
            var rows = host.ViewModel.Rows.ToArray();
            Assert.All(rows, row => Assert.True(row.IsFrameNeutral));

            host.ViewModel.Expression = "t + 1";
            host.ViewModel.RefreshExpressionPreviewNow();
            await host.LayoutAsync(1280, 800);
            Assert.All(rows, row => Assert.Equal(FrameAccuracy.Neutral, row.PreviewBeforeFrameAccuracy));

            var comparison = Assert.IsType<Core.Session.ExpressionChapterComparison>(rows[0].PreviewComparison);
            var neutralCandidateFrames = comparison.CandidateFrames is { } candidateFrames
                ? candidateFrames with { Accuracy = FrameAccuracy.Neutral }
                : new Core.Session.ExpressionFrameValue(
                    rows[0].PreviewFrames,
                    null,
                    FrameRateValue.Unknown,
                    FrameAccuracy.Neutral);
            rows[0].UpdatePreviewComparison(
                comparison with { CandidateFrames = neutralCandidateFrames },
                host.ViewModel.DisplayFrameRate,
                host.Localizer.GetString("Expression.Value.NotCalculated"));
            await host.LayoutAsync(1280, 800);
            AssertFramePreviewColor(host, rows[0], rows[0].PreviewBeforeFrames,
                ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameNeutralBrushKey);
            AssertFramePreviewColor(host, rows[0], rows[0].PreviewFrames,
                ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameNeutralBrushKey);

            rows[0].UpdatePreviewComparison(
                comparison,
                host.ViewModel.DisplayFrameRate,
                host.Localizer.GetString("Expression.Value.NotCalculated"));
            await host.ViewModel.CancelContentPreviewCommand.ExecuteAsync();
            await host.LayoutAsync(1280, 800);
            Assert.All(rows, row => Assert.Null(row.PreviewComparison));
            AssertNormalFrameColor(host, rows[0], rows[0].FramesInfo,
                ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameNeutralBrushKey);
        }
        finally
        {
            foreach (var (key, value) in originalResources)
            {
                application.Resources[key] = value;
            }

            application.RequestedThemeVariant = originalThemeVariant;
        }
    }

    [AvaloniaFact]
    public async Task History_button_tracks_document_session_availability()
    {
        using var host = new MainWindowHeadlessTestHost();
        await host.LayoutAsync();
        var historyButton = host.RequiredControl<Button>("HistoryButton");

        Assert.False(historyButton.IsEnabled);

        await host.LoadAsync("movie.txt");
        Assert.True(historyButton.IsEnabled);
        Assert.Equal("HistoryButton", AutomationProperties.GetAutomationId(historyButton));
    }

    [AvaloniaFact]
    public async Task Empty_state_and_loaded_grid_share_the_same_workspace()
    {
        using var host = new MainWindowHeadlessTestHost([]);
        await host.LayoutAsync(width: 760, height: 600);
        var grid = host.RequiredControl<DataGrid>("ChapterGrid");
        var workspace = host.RequiredControl<Grid>("ChapterWorkspaceGrid");
        var emptyImage = host.RequiredControl<Control>("ChapterGridEmptyImage");
        var emptyBounds = grid.Bounds;

        Assert.True(emptyImage.IsVisible);
        Assert.False(emptyImage.IsHitTestVisible);
        Assert.True(host.ViewModel.IsChapterGridEmpty);

        await host.LoadAsync("movie.txt");
        await host.LayoutAsync(width: 760, height: 600);

        Assert.False(emptyImage.IsVisible);
        Assert.False(host.ViewModel.IsChapterGridEmpty);
        Assert.Equal(emptyBounds.X, grid.Bounds.X);
        Assert.Equal(emptyBounds.Y, grid.Bounds.Y);
        Assert.Equal(emptyBounds.Width, grid.Bounds.Width);
        Assert.True(grid.Bounds.Height > 0);
        Assert.Single(workspace.RowDefinitions);
    }

    [AvaloniaFact]
    public async Task Invalid_expression_preview_clears_inline_values_and_cannot_be_applied()
    {
        using var host = new MainWindowHeadlessTestHost();
        await host.LoadAsync("movie.txt");
        host.ViewModel.Expression = "t + 1";
        host.ViewModel.RefreshExpressionPreviewNow();
        Assert.True(host.ViewModel.CanApplyContentPreview);
        host.ViewModel.OrderShift = 1;
        Assert.True(host.ViewModel.CanApplyContentPreview);

        host.ViewModel.Expression = "t + (";
        host.ViewModel.RefreshExpressionPreviewNow();
        await host.LayoutAsync(width: 760, height: 520);

        Assert.Null(host.Window.FindControl<Control>("ContentPreviewRegion"));
        Assert.False(host.ViewModel.CanApplyContentPreview);
        Assert.False(host.RequiredControl<Button>("ApplyContentPreviewButton").IsEnabled);
        Assert.False(host.ViewModel.Rows[0].HasPreviewTimeChange);
        Assert.False(host.RequiredControl<DataGrid>("ChapterGrid").IsReadOnly);
        Assert.NotEmpty(host.ViewModel.ExpressionPreviewText);
        Assert.Equal(host.ViewModel.ExpressionPreviewText, host.RequiredControl<Control>("ExpressionBox").GetValue(ToolTip.TipProperty));

        await host.ViewModel.CancelContentPreviewCommand.ExecuteAsync();
        await host.LayoutAsync(width: 760, height: 520);
        Assert.Null(host.Window.FindControl<Control>("ContentPreviewDetailsButton"));
    }

    [AvaloniaFact]
    public async Task Naming_order_and_frame_rate_candidates_project_into_the_original_rows()
    {
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.txt",
            MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Ogm, "movie.txt", "Intro", "Ending")));
        await host.LoadAsync("movie.txt");
        host.ViewModel.AutoGenerateNames = false;
        host.ViewModel.UseTemplateNames = false;
        host.ViewModel.OrderShift = 0;
        await host.ViewModel.PreviewContentOptionsCommand.ExecuteAsync();
        Assert.False(host.ViewModel.CanApplyContentPreview);
        await host.ViewModel.CancelContentPreviewCommand.ExecuteAsync();

        host.ViewModel.AutoGenerateNames = true;
        host.ViewModel.OrderShift = 2;
        await host.ViewModel.PreviewContentOptionsCommand.ExecuteAsync();
        await host.LayoutAsync(width: 760, height: 600);

        Assert.True(host.RequiredControl<Button>("ApplyContentPreviewButton").IsVisible);
        Assert.Null(host.Window.FindControl<Control>("ContentPreviewDetailsButton"));
        Assert.True(host.ViewModel.CanApplyContentPreview);
        Assert.Empty(host.ViewModel.ContentPreviewMetadataTooltip);
        Assert.Empty(host.ViewModel.ExpressionPreviewText);
        Assert.Equal(1, host.ViewModel.Rows[0].Number);
        Assert.True(host.ViewModel.Rows[0].HasPreviewNumberChange);
        Assert.Equal("3", host.ViewModel.Rows[0].PreviewNumber);

        host.ViewModel.OrderShift = 3;
        await host.ViewModel.PreviewContentOptionsCommand.ExecuteAsync();
        Assert.Equal("4", host.ViewModel.Rows[0].PreviewNumber);
        Assert.True(host.ViewModel.Rows[0].HasPreviewNumberChange);
        Assert.True(host.ViewModel.CanApplyContentPreview);

        await host.ViewModel.CancelContentPreviewCommand.ExecuteAsync();
        host.ViewModel.SelectedFrameRateIndex = 1;
        await host.ViewModel.ChangeFpsCommand.ExecuteAsync();
        await host.LayoutAsync(width: 760, height: 600);

        Assert.True(host.RequiredControl<Button>("ApplyContentPreviewButton").IsVisible);
        Assert.Contains(host.Localizer.GetString("Expression.Property.FrameRate"), host.ViewModel.ContentPreviewMetadataTooltip, StringComparison.Ordinal);
        Assert.Empty(host.ViewModel.ExpressionPreviewText);
    }

    [AvaloniaFact]
    public async Task Frame_rate_property_only_preview_keeps_missing_row_values_and_exposes_metadata_on_apply()
    {
        var info = new ChapterSet(
            "movie.txt",
            "movie.txt",
            ChapterImportFormat.Ogm,
            FrameRateValue.Approximate(24m),
            TimeSpan.Zero,
            [new Chapter(1, TimeSpan.Zero, "Opening")]);
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.txt",
            new ChapterImportEntry("movie.txt", "movie.txt", info)));
        await host.LoadAsync("movie.txt");
        var row = Assert.Single(host.ViewModel.Rows);
        var original = (row.TimeText, row.Name, row.Number, row.FramesInfo);
        host.ViewModel.SelectedFrameRateIndex = 1;
        await host.ViewModel.ChangeFpsCommand.ExecuteAsync();
        await host.LayoutAsync(760, 600);

        Assert.True(host.ViewModel.CanApplyContentPreview);
        Assert.True(host.ViewModel.IsInlineCandidateVisible);
        Assert.Equal(original, (row.TimeText, row.Name, row.Number, row.FramesInfo));
        Assert.False(row.HasPreviewTimeChange);
        Assert.False(row.HasPreviewNameChange);
        Assert.False(row.HasPreviewNumberChange);
        Assert.False(row.HasPreviewFramesChange);
        var applyButton = host.RequiredControl<Button>("ApplyContentPreviewButton");
        Assert.NotEmpty(host.ViewModel.ContentPreviewMetadataTooltip);
        Assert.Equal(host.ViewModel.ContentPreviewMetadataTooltip, applyButton.GetValue(ToolTip.TipProperty));
        Assert.DoesNotContain("Opening", host.ViewModel.ContentPreviewMetadataTooltip, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task Inline_projection_formats_preview_times_to_milliseconds()
    {
        var start = TimeSpan.FromTicks(1_000);
        var info = new ChapterSet(
            "movie.txt",
            "movie.txt",
            ChapterImportFormat.Ogm,
            FrameRateValue.Rational(24, 1),
            start,
            [new Chapter(1, start, "Submillisecond")]);
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.txt",
            new ChapterImportEntry("movie.txt", "movie.txt", info)));
        await host.LoadAsync("movie.txt");
        host.ViewModel.Expression = "t + 0.0006";
        host.ViewModel.RefreshExpressionPreviewNow();
        await host.LayoutAsync(1280, 800);

        var row = Assert.Single(host.ViewModel.Rows);
        Assert.True(host.ViewModel.CanApplyContentPreview);
        Assert.False(row.IsNarrowPreviewLayout);
        Assert.True(row.HasPreviewTimeChange);
        Assert.Equal("00:00:00.000", row.PreviewBeforeTimeText);
        Assert.Equal("00:00:00.001", row.PreviewTimeText);
        Assert.Equal("+00:00:00.001", row.PreviewTimeDelta);

        var grid = host.RequiredControl<DataGrid>("ChapterGrid");
        var timeCell = Assert.Single(grid.GetVisualDescendants().OfType<DataGridCell>(), cell =>
            ReferenceEquals(cell.DataContext, row)
            && cell.GetVisualDescendants().OfType<TextBlock>().Any(block => block.Text == row.PreviewBeforeTimeText));
        MainWindowHeadlessTestHost.CaptureRenderedFrame(host.Window,
            "artifacts/compact-content-preview-review/preview-submillisecond.png");
        Assert.DoesNotContain(timeCell.GetVisualDescendants().OfType<TextBlock>(),
            block => block.IsVisible && string.Equals(block.Text, row.PreviewTimeDelta, StringComparison.Ordinal));
        foreach (var text in new[] { row.PreviewBeforeTimeText, row.PreviewTimeText })
        {
            var textBlocks = timeCell.GetVisualDescendants().OfType<TextBlock>()
                .Where(block => block.IsVisible
                    && block.GetVisualAncestors().Any(ancestor => ancestor is StackPanel)
                    && string.Equals(block.Text, text, StringComparison.Ordinal))
                .ToArray();
            Assert.NotEmpty(textBlocks);
            foreach (var textBlock in textBlocks)
            {
                var position = textBlock.TranslatePoint(new Point(0, 0), timeCell);
                Assert.NotNull(position);
                Assert.True(position.Value.X >= 0, $"{text}: x={position.Value.X}, cell={timeCell.Bounds}");
                Assert.True(position.Value.Y >= 0, $"{text}: y={position.Value.Y}, cell={timeCell.Bounds}");
                Assert.True(position.Value.X + textBlock.Bounds.Width <= timeCell.Bounds.Width,
                    $"{text}: right={position.Value.X + textBlock.Bounds.Width}, cell={timeCell.Bounds}");
                Assert.True(position.Value.Y + textBlock.Bounds.Height <= timeCell.Bounds.Height,
                    $"{text}: pos={position.Value}, bounds={textBlock.Bounds}, bottom={position.Value.Y + textBlock.Bounds.Height}, cell={timeCell.Bounds}");
            }
        }
    }

    [AvaloniaFact]
    public async Task Missing_source_frame_information_preserves_the_visible_calculated_zero_frame()
    {
        var info = new ChapterSet(
            "movie.txt",
            "movie.txt",
            ChapterImportFormat.Ogm,
            FrameRateValue.Unknown,
            TimeSpan.Zero,
            [new Chapter(1, TimeSpan.Zero, "Opening")]);
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.txt",
            new ChapterImportEntry("movie.txt", "movie.txt", info)));
        await host.LoadAsync("movie.txt");
        host.ViewModel.Expression = "t";
        host.ViewModel.RefreshExpressionPreviewNow();
        await host.LayoutAsync(1280, 800);

        var row = Assert.Single(host.ViewModel.Rows);
        Assert.False(host.ViewModel.CanApplyContentPreview);
        Assert.False(row.HasPreviewFramesChange);
        Assert.True(row.PreviewComparison?.BeforeFrames?.IsMissing);
        Assert.Equal("0", row.FramesInfo);
        Assert.Empty(row.PreviewBeforeFrames);
        Assert.Empty(row.PreviewFrames);
        Assert.True(host.ContainsRenderedText("0"));

        var comparison = row.PreviewComparison;
        row.FramesInfo = string.Empty;
        row.UpdatePreviewComparison(null, host.ViewModel.DisplayFrameRate, host.Localizer.GetString("Expression.Value.NotCalculated"));
        row.UpdatePreviewComparison(comparison, host.ViewModel.DisplayFrameRate, host.Localizer.GetString("Expression.Value.NotCalculated"));
        row.PreviewBeforeFrames = row.PreviewFrameBaseline;
        Assert.Equal(host.Localizer.GetString("Expression.Value.NotCalculated"), row.PreviewBeforeFrames);
    }
}
