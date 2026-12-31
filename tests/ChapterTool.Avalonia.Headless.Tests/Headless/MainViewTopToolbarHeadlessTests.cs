using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using ChapterTool.Avalonia.UI.Localization;

namespace ChapterTool.Avalonia.Headless.Tests.Headless;

[Collection(AvaloniaHeadlessTestCollection.Name)]
public sealed class MainViewTopToolbarHeadlessTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Empty_and_loaded_views_keep_options_above_status_bar(bool loadDocument)
    {
        using var host = new MainWindowHeadlessTestHost(
            MainWindowHeadlessTestHost.ImportResult(
                "movie.ogm",
                MainWindowHeadlessTestHost.Entry(ChapterTool.Core.Models.ChapterImportFormat.Ogm, "movie.ogm", "Opening", "Ending")),
            new AppLocalizationManager("zh-CN"));
        host.Window.Content = null;
        if (loadDocument)
        {
            await host.ViewModel.LoadCommand.ExecuteAsync("movie.ogm");
        }

        var window = new Window
        {
            Content = host.MainView,
            Width = 760,
            Height = 600
        };

        try
        {
            window.Show();
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

            var load = host.RequiredControl<Control>("LoadButton");
            var save = host.RequiredControl<Control>("SaveButton");
            var actions = host.RequiredControl<Control>("RoundFramesBox");
            var actionsGroup = host.RequiredControl<Control>("TopToolbarActionsGroup");
            var frameRate = host.RequiredControl<Control>("FrameRateBox");
            var frameRateGroup = host.RequiredControl<Control>("TopToolbarFrameRateGroup");
            var clip = host.RequiredControl<ComboBox>("ClipBox");
            var workspace = host.RequiredControl<Control>("ChapterWorkspaceGrid");
            var options = host.RequiredControl<Control>("AdvancedOptionsScroll");
            var status = host.RequiredControl<Control>("StatusBar");
            var loadOrigin = load.TranslatePoint(new Point(0, 0), window);
            var saveOrigin = save.TranslatePoint(new Point(0, 0), window);
            var actionsOrigin = actions.TranslatePoint(new Point(0, 0), window);
            var actionsGroupOrigin = actionsGroup.TranslatePoint(new Point(0, 0), window);
            var frameRateOrigin = frameRate.TranslatePoint(new Point(0, 0), window);
            var frameRateGroupOrigin = frameRateGroup.TranslatePoint(new Point(0, 0), window);
            var clipOrigin = loadDocument ? clip.TranslatePoint(new Point(0, 0), window) : null;
            var workspaceOrigin = workspace.TranslatePoint(new Point(0, 0), window);
            var optionsOrigin = options.TranslatePoint(new Point(0, 0), window);
            var statusOrigin = status.TranslatePoint(new Point(0, 0), window);

            Assert.NotNull(loadOrigin);
            Assert.NotNull(saveOrigin);
            Assert.NotNull(actionsOrigin);
            Assert.NotNull(actionsGroupOrigin);
            Assert.NotNull(frameRateOrigin);
            Assert.NotNull(frameRateGroupOrigin);
            Assert.NotNull(workspaceOrigin);
            Assert.NotNull(optionsOrigin);
            Assert.NotNull(statusOrigin);
            Assert.True(load.IsEffectivelyVisible && load.Bounds.Width > 0 && load.Bounds.Height > 0,
                $"Load must remain visible in the {(loadDocument ? "loaded" : "empty")} state.");
            Assert.True(save.IsEffectivelyVisible && save.Bounds.Width > 0 && save.Bounds.Height > 0,
                $"Save must remain visible in the {(loadDocument ? "loaded" : "empty")} state.");
            Assert.InRange(loadOrigin.Value.X, 0, window.Bounds.Width - load.Bounds.Width + 1);
            Assert.InRange(saveOrigin.Value.X, 0, window.Bounds.Width - save.Bounds.Width + 1);
            var toolbar = host.RequiredControl<Grid>("TopToolbarGrid");
            if (loadDocument && toolbar.RowDefinitions.Count == 2)
            {
                Assert.Equal(0, Grid.GetRow(frameRateGroup));
                Assert.Equal(2, Grid.GetColumn(frameRateGroup));
                Assert.Equal(1, Grid.GetRow(actionsGroup));
                Assert.True(loadOrigin.Value.Y < actionsGroupOrigin.Value.Y);
                Assert.InRange(Math.Abs(frameRateOrigin.Value.Y - loadOrigin.Value.Y), 0, 12);
                Assert.True(actionsGroupOrigin.Value.Y < workspaceOrigin.Value.Y);
                Assert.InRange(
                    actionsOrigin.Value.Y - (loadOrigin.Value.Y + load.Bounds.Height),
                    0,
                    16);
            }
            else
            {
                Assert.Single(toolbar.RowDefinitions);
                Assert.Equal(0, Grid.GetRow(actionsGroup));
                Assert.Equal(0, Grid.GetRow(frameRateGroup));
                Assert.InRange(Math.Abs(frameRateOrigin.Value.Y - loadOrigin.Value.Y), 0, 12);
                Assert.InRange(Math.Abs(actionsOrigin.Value.Y - loadOrigin.Value.Y), 0, 12);
                Assert.True(loadOrigin.Value.Y < workspaceOrigin.Value.Y);
            }
            Assert.True(workspaceOrigin.Value.Y < optionsOrigin.Value.Y);
            Assert.True(workspace.Bounds.Height > 128,
                $"The grid workspace must take the available middle track; actual height={workspace.Bounds.Height}.");

            var grid = host.RequiredControl<DataGrid>("ChapterGrid");
            if (loadDocument)
            {
                var lastRow = Assert.Single(grid.GetVisualDescendants().OfType<DataGridRow>(), row =>
                    row.IsVisible && Equals(row.DataContext, host.ViewModel.Rows[^1]));
                var lastRowOrigin = lastRow.TranslatePoint(new Point(0, 0), window);
                Assert.NotNull(lastRowOrigin);
                Assert.True(lastRowOrigin.Value.Y + lastRow.Bounds.Height <= workspaceOrigin.Value.Y + workspace.Bounds.Height + 1,
                    "The last realized chapter row must remain within the expandable grid viewport.");
            }

            Assert.InRange(
                optionsOrigin.Value.Y - (workspaceOrigin.Value.Y + workspace.Bounds.Height),
                0,
                24);

            var optionsToStatusGap = statusOrigin.Value.Y - (optionsOrigin.Value.Y + options.Bounds.Height);
            Assert.InRange(optionsToStatusGap, 0, 24);
            MainWindowHeadlessTestHost.CaptureRenderedFrame(
                window,
                $"artifacts/main-layout/default-760x600-{(loadDocument ? "loaded" : "empty")}.png");

            if (!loadDocument)
            {
                await host.ViewModel.LoadCommand.ExecuteAsync("movie.ogm");
                await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

                Assert.True(clip.IsVisible);
                var loadedClipOrigin = clip.TranslatePoint(new Point(0, 0), window);
                Assert.NotNull(loadedClipOrigin);
                Assert.InRange(clip.Bounds.Width, 1, 288);
                Assert.True(clip.Bounds.Width < 288, $"Short clip labels should not stretch the selector to its maximum width; actual width={clip.Bounds.Width}.");
                Assert.Equal(0, Grid.GetRow(clip));
                Assert.Equal(1, Grid.GetColumn(clip));
                Assert.Equal(1, Grid.GetRow(host.RequiredControl<Control>("TopToolbarActionsGroup")));
                Assert.InRange(Math.Abs(loadedClipOrigin!.Value.Y - loadOrigin.Value.Y), 0, 12);
            }
        }
        finally
        {
            await MainWindowHeadlessTestHost.CloseWindowAsync(window);
        }
    }

    [AvaloniaFact]
    public async Task Top_toolbar_actions_and_selectors_remain_visible_and_reachable_at_narrow_widths()
    {
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.txt",
            MainWindowHeadlessTestHost.Entry(ChapterTool.Core.Models.ChapterImportFormat.Ogm, "First", "Opening"),
            MainWindowHeadlessTestHost.Entry(ChapterTool.Core.Models.ChapterImportFormat.Ogm, "Second", "Ending")));
        host.Window.Content = null;
        await host.ViewModel.LoadCommand.ExecuteAsync("movie.txt");

        var window = new Window
        {
            Content = host.MainView,
            Width = 320,
            Height = 640
        };
        var reachableControls = new Control[]
        {
            host.RequiredControl<Control>("LoadButton"),
            host.RequiredControl<Control>("SaveButton"),
            host.RequiredControl<Control>("ClipBox"),
            host.RequiredControl<Control>("RoundFramesBox"),
            host.RequiredControl<Control>("HistoryButton"),
            host.RequiredControl<Control>("PreviewButton"),
            host.RequiredControl<Control>("RefreshButton"),
            host.RequiredControl<Control>("SettingsButton"),
            host.RequiredControl<Control>("FrameRateBox"),
            host.RequiredControl<Control>("ChangeFpsButton")
        };

        try
        {
            foreach (var width in new[] { 320d, 390d, 520d })
            {
                window.Width = width;
                window.Show();
                await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

                var toolbar = host.RequiredControl<Control>("TopToolbarGrid");
                Assert.True(toolbar.IsEffectivelyVisible);
                foreach (var control in reachableControls)
                {
                    Assert.True(control.IsEffectivelyVisible, $"{control.Name} is not visible at {width}px.");
                    Assert.True(control.Bounds.Width > 0 && control.Bounds.Height > 0,
                        $"{control.Name} has no hit area at {width}px.");
                    var origin = control.TranslatePoint(new Point(0, 0), window);
                    Assert.NotNull(origin);
                    Assert.True(origin!.Value.X >= 0 && origin.Value.Y >= 0,
                        $"{control.Name} starts outside the window at {width}px.");
                    Assert.True(origin.Value.X + control.Bounds.Width <= window.Bounds.Width + 1,
                        $"{control.Name} is clipped horizontally at {width}px.");
                    Assert.True(origin.Value.Y + control.Bounds.Height <= window.Bounds.Height + 1,
                        $"{control.Name} is clipped vertically at {width}px.");
                }
            }
        }
        finally
        {
            await MainWindowHeadlessTestHost.CloseWindowAsync(window);
        }
    }

    [AvaloniaFact]
    public async Task Clip_selector_shares_toolbar_row_and_options_follow_short_grid_at_retina_default_width()
    {
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.mpls",
            0,
            MainWindowHeadlessTestHost.Entry(ChapterTool.Core.Models.ChapterImportFormat.Mpls, "00001.mpls", "Clip A Start", "Clip A End"),
            MainWindowHeadlessTestHost.Entry(ChapterTool.Core.Models.ChapterImportFormat.Mpls, "00002.mpls", "Clip B Start", "Clip B End")));
        host.Window.Content = null;
        await host.ViewModel.LoadCommand.ExecuteAsync("movie.mpls");

        var window = new Window
        {
            Content = host.MainView,
            Width = 750,
            Height = 615
        };

        try
        {
            window.Show();
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

            var clipSelector = host.RequiredControl<ComboBox>("ClipBox");
            clipSelector.SelectedIndex = 1;
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
            Assert.Equal(1, host.ViewModel.SelectedClipIndex);
            Assert.Contains("00002", clipSelector.SelectionBoxItem?.ToString(), StringComparison.Ordinal);
            Assert.Equal("Clip B Start", host.ViewModel.Rows[0].Name);

            var chapterGrid = host.RequiredControl<DataGrid>("ChapterGrid");
            var finalRow = Assert.Single(chapterGrid.GetVisualDescendants().OfType<DataGridRow>(), row =>
                row.IsVisible && Equals(row.DataContext, host.ViewModel.Rows[^1]));
            var finalRowOrigin = finalRow.TranslatePoint(new Point(0, 0), window);
            var options = host.RequiredControl<Control>("AdvancedOptionsScroll");
            var optionsOrigin = options.TranslatePoint(new Point(0, 0), window);
            Assert.NotNull(finalRowOrigin);
            Assert.NotNull(optionsOrigin);
            var emptyTail = optionsOrigin!.Value.Y - (finalRowOrigin!.Value.Y + finalRow.Bounds.Height);
            var workspace = host.RequiredControl<Control>("ChapterWorkspaceGrid");
            var workspaceOrigin = workspace.TranslatePoint(new Point(0, 0), window);
            var status = host.RequiredControl<Control>("StatusBar");
            var statusOrigin = status.TranslatePoint(new Point(0, 0), window);
            Assert.NotNull(workspaceOrigin);
            Assert.NotNull(statusOrigin);
            var workspaceToOptions = optionsOrigin.Value.Y - (workspaceOrigin.Value.Y + workspace.Bounds.Height);
            var optionsToStatus = statusOrigin.Value.Y - (optionsOrigin.Value.Y + options.Bounds.Height);
            var lastRowToOptions = emptyTail;
            Assert.InRange(workspaceToOptions, 0, 24);
            Assert.InRange(optionsToStatus, 0, 24);
            Assert.InRange(lastRowToOptions, 0, workspace.Bounds.Height + 24);
            MainWindowHeadlessTestHost.CaptureRenderedFrame(window, "artifacts/clip-options-layout/retina-750-loaded-options.png");
        }
        finally
        {
            await MainWindowHeadlessTestHost.CloseWindowAsync(window);
        }
    }

    [AvaloniaFact]
    public async Task Expanded_options_follow_two_row_ogm_grid_at_retina_default_width()
    {
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.ogm",
            MainWindowHeadlessTestHost.Entry(ChapterTool.Core.Models.ChapterImportFormat.Ogm, "movie.ogm", "Opening", "Ending")));
        host.Window.Content = null;
        await host.ViewModel.LoadCommand.ExecuteAsync("movie.ogm");

        var window = new Window
        {
            Content = host.MainView,
            Width = 750,
            Height = 615
        };

        try
        {
            window.Show();
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

            var chapterGrid = host.RequiredControl<DataGrid>("ChapterGrid");
            var finalRow = Assert.Single(chapterGrid.GetVisualDescendants().OfType<DataGridRow>(), row =>
                row.IsVisible && Equals(row.DataContext, host.ViewModel.Rows[^1]));
            var finalRowOrigin = finalRow.TranslatePoint(new Point(0, 0), window);
            var options = host.RequiredControl<Control>("AdvancedOptionsScroll");
            var optionsOrigin = options.TranslatePoint(new Point(0, 0), window);
            var workspace = host.RequiredControl<Control>("ChapterWorkspaceGrid");
            var workspaceOrigin = workspace.TranslatePoint(new Point(0, 0), window);
            var status = host.RequiredControl<Control>("StatusBar");
            var statusOrigin = status.TranslatePoint(new Point(0, 0), window);
            Assert.NotNull(finalRowOrigin);
            Assert.NotNull(optionsOrigin);
            Assert.NotNull(workspaceOrigin);
            Assert.NotNull(statusOrigin);
            var emptyTail = optionsOrigin!.Value.Y - (finalRowOrigin!.Value.Y + finalRow.Bounds.Height);
            var workspaceToOptions = optionsOrigin.Value.Y - (workspaceOrigin.Value.Y + workspace.Bounds.Height);
            var optionsToStatus = statusOrigin.Value.Y - (optionsOrigin.Value.Y + options.Bounds.Height);
            Assert.InRange(workspaceToOptions, 0, 24);
            Assert.InRange(optionsToStatus, 0, 24);
            Assert.InRange(emptyTail, 0, workspace.Bounds.Height + 24);
            MainWindowHeadlessTestHost.CaptureRenderedFrame(window, "artifacts/clip-options-layout/ogm-retina-750-loaded-options.png");
        }
        finally
        {
            await MainWindowHeadlessTestHost.CloseWindowAsync(window);
        }
    }

    [AvaloniaFact]
    public async Task Narrow_clip_selector_stays_bounded_and_trims_long_clip_labels()
    {
        const string longClipName = "Disc 01 - The exceptionally long director's cut with restored scenes and bonus material";
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.mpls",
            0,
            MainWindowHeadlessTestHost.Entry(ChapterTool.Core.Models.ChapterImportFormat.Mpls, "Clip A", "Opening"),
            MainWindowHeadlessTestHost.Entry(ChapterTool.Core.Models.ChapterImportFormat.Mpls, longClipName, "Ending")));
        host.Window.Content = null;
        await host.ViewModel.LoadCommand.ExecuteAsync("movie.mpls");

        var window = new Window
        {
            Content = host.MainView,
            Width = 760,
            Height = 600
        };

        try
        {
            window.Show();
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

            var clipSelector = host.RequiredControl<ComboBox>("ClipBox");
            Assert.True(clipSelector.IsEffectivelyVisible);
            Assert.InRange(clipSelector.Bounds.Width, 1, 288);
            Assert.Equal(HorizontalAlignment.Left, clipSelector.HorizontalAlignment);
            Assert.Equal(288, clipSelector.MaxWidth);

            var selectedLabel = host.ViewModel.ClipDisplayOptions[1].DisplayText;
            clipSelector.SelectedIndex = 1;
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

            Assert.Equal(1, host.ViewModel.SelectedClipIndex);
            Assert.Equal(selectedLabel, clipSelector.SelectionBoxItem?.ToString());
            Assert.Equal("Ending", host.ViewModel.Rows[0].Name);
            var selectionText = Assert.Single(clipSelector.GetVisualDescendants().OfType<TextBlock>(),
                textBlock => textBlock.Text == selectedLabel);
            Assert.Equal(TextTrimming.CharacterEllipsis, selectionText.TextTrimming);
            Assert.True(selectionText.Bounds.Width <= clipSelector.Bounds.Width - 40,
                $"The selection text must leave room for the drop-down affordance; text={selectionText.Bounds.Width}, selector={clipSelector.Bounds.Width}.");

            MainWindowHeadlessTestHost.CaptureRenderedFrame(window, "artifacts/main-layout/narrow-long-clip-760x600.png");
        }
        finally
        {
            await MainWindowHeadlessTestHost.CloseWindowAsync(window);
        }
    }
}
