using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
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

            AssertWorkflowRegions(host, window);
            Assert.Equal(loadDocument ? 2 : 0, host.ViewModel.Rows.Count);
            MainWindowHeadlessTestHost.CaptureRenderedFrame(
                window,
                $"artifacts/main-layout/default-760x600-{(loadDocument ? "loaded" : "empty")}.png");

            if (!loadDocument)
            {
                await host.ViewModel.LoadCommand.ExecuteAsync("movie.ogm");
                await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

                Assert.True(host.RequiredControl<ComboBox>("ClipBox").IsEffectivelyVisible);
                Assert.Equal(["Opening", "Ending"], host.ViewModel.Rows.Select(row => row.Name));
                AssertWorkflowRegions(host, window);
            }
        }
        finally
        {
            await MainWindowHeadlessTestHost.CloseWindowAsync(window);
        }
    }

    [AvaloniaFact]
    public async Task Switching_clips_replaces_rows_and_keeps_options_accessible()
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

            Assert.Equal("Clip B End", host.ViewModel.Rows[^1].Name);
            AssertWorkflowRegions(host, window);
            MainWindowHeadlessTestHost.CaptureRenderedFrame(window, "artifacts/clip-options-layout/retina-750-loaded-options.png");
        }
        finally
        {
            await MainWindowHeadlessTestHost.CloseWindowAsync(window);
        }
    }

    private static void AssertWorkflowRegions(MainWindowHeadlessTestHost host, Window window)
    {
        var previousBottom = 0d;
        foreach (var name in new[] { "TopToolbarGrid", "ChapterWorkspaceGrid", "AdvancedOptionsScroll", "StatusBar" })
        {
            var region = host.RequiredControl<Control>(name);
            var origin = region.TranslatePoint(default, window);
            Assert.NotNull(origin);
            Assert.True(region.IsEffectivelyVisible && region.Bounds.Height > 0, $"{name} is not visible.");
            Assert.True(origin.Value.Y >= previousBottom, $"{name} overlaps the preceding region.");
            previousBottom = origin.Value.Y + region.Bounds.Height;
            Assert.True(previousBottom <= window.Bounds.Height, $"{name} is clipped by the window.");
        }

        if (host.ViewModel.Rows.Count > 0)
        {
            var grid = host.RequiredControl<DataGrid>("ChapterGrid");
            Assert.Contains(grid.GetVisualDescendants().OfType<DataGridRow>(),
                row => row.IsEffectivelyVisible && Equals(row.DataContext, host.ViewModel.Rows[^1]));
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
            var selectedLabel = host.ViewModel.ClipDisplayOptions[1].DisplayText;
            clipSelector.SelectedIndex = 1;
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

            Assert.Equal(1, host.ViewModel.SelectedClipIndex);
            Assert.Equal(selectedLabel, clipSelector.SelectionBoxItem?.ToString());
            Assert.Equal("Ending", host.ViewModel.Rows[0].Name);
            var selectionText = Assert.Single(clipSelector.GetVisualDescendants().OfType<TextBlock>(),
                textBlock => textBlock.Text == selectedLabel);
            Assert.Equal(TextTrimming.CharacterEllipsis, selectionText.TextTrimming);
            AssertWorkflowRegions(host, window);
            MainWindowHeadlessTestHost.CaptureRenderedFrame(window, "artifacts/main-layout/narrow-long-clip-760x600.png");
        }
        finally
        {
            await MainWindowHeadlessTestHost.CloseWindowAsync(window);
        }
    }
}
