using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using ChapterTool.Avalonia.UI.Localization;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Avalonia.UI.ViewModels;
using ChapterTool.Avalonia.UI.Views;
using ChapterTool.Avalonia.UI.Views.Controls;
using ChapterTool.Core.Importing;
using ChapterTool.Core.Models;
using ChapterTool.Core.Transform;

namespace ChapterTool.Avalonia.Headless.Tests.Headless;

[Collection(AvaloniaHeadlessTestCollection.Name)]
public sealed class ChapterGridResponsiveHeadlessTests
{
    private static readonly (double Width, double Height)[] Viewports =
    [
        (320, 640),
        (390, 844),
        (520, 600),
        (844, 390),
        (1280, 800),
        (1920, 1080)
    ];

    [AvaloniaTheory]
    [InlineData("en-US")]
    [InlineData("zh-CN")]
    [InlineData("ja-JP")]
    public async Task Grid_columns_editors_and_candidates_remain_usable_across_viewports(string culture)
    {
        var source = new ChapterSet(
            "movie.txt",
            "movie.txt",
            ChapterImportFormat.Ogm,
            FrameRateValue.Approximate(24000m / 1001m),
            TimeSpan.FromTicks(520_942_000),
            [
                new Chapter(1, TimeSpan.FromTicks(520_940_000), "A chapter name that remains editable"),
                new Chapter(2, TimeSpan.FromTicks(520_942_000), "A second chapter")
            ]);
        using var host = new MainWindowHeadlessTestHost(
            MainWindowHeadlessTestHost.ImportResult(
                "movie.txt",
                new ChapterImportEntry("movie", "movie", source)),
            new AppLocalizationManager(culture));
        await host.ViewModel.LoadCommand.ExecuteAsync("movie.txt");
        host.Window.Content = null;

        var presenter = new EmbeddedToolPresenter();
        var mainView = new MainView(host.ViewModel, _ => host.FilePickerService, presenter);
        var window = new Window { Content = mainView, Width = 1920, Height = 1080 };
        var grid = Assert.IsType<DataGrid>(mainView.FindControl<DataGrid>("ChapterGrid"));
        var row = host.ViewModel.Rows[0];
        var timeColumn = Assert.Single(grid.Columns, column => column.Tag?.ToString() == ChapterGridColumnIds.Time);
        var nameColumn = Assert.Single(grid.Columns, column => column.Tag?.ToString() == ChapterGridColumnIds.Name);
        var framesColumn = Assert.Single(grid.Columns, column => column.Tag?.ToString() == ChapterGridColumnIds.Frames);

        Assert.Equal(ScrollBarVisibility.Auto, ScrollViewer.GetHorizontalScrollBarVisibility(grid));
        Assert.True(timeColumn.MinWidth >= 180);
        Assert.True(nameColumn.MinWidth >= 160);
        Assert.True(framesColumn.MinWidth >= 200);

        grid.SelectedItem = row;
        const double userNameWidth = 240;
        try
        {
            window.Show();
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
            nameColumn.Width = new DataGridLength(userNameWidth, DataGridLengthUnitType.Pixel);
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
            foreach (var (width, height) in Viewports)
            {
                window.Width = width;
                window.Height = height;
                await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
                Assert.InRange(Math.Abs(window.ClientSize.Width - width), 0, 1);
                Assert.InRange(grid.Bounds.Width, 1, window.ClientSize.Width + 1);
                Assert.Equal(DataGridLengthUnitType.Pixel, nameColumn.Width.UnitType);
                Assert.Equal(userNameWidth, nameColumn.Width.Value);
                if (width == 320)
                {
                    var columnExtent = grid.Columns.Sum(column => column.ActualWidth);
                    Assert.True(columnExtent > grid.Bounds.Width,
                        $"Expected horizontal overflow at {width}x{height}; columns={columnExtent}, grid={grid.Bounds.Width}.");
                }
                grid.ScrollIntoView(row, timeColumn);
                await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
                Assert.True(row.ShowNormalTime,
                    $"Expected normal time display before preview is set; row time={row.TimeText}.");
                var matchingRows = grid.GetVisualDescendants().OfType<DataGridRow>()
                    .Where(item => ReferenceEquals(item.DataContext, row))
                    .ToArray();
                Assert.True(matchingRows.Length == 1,
                    $"Expected one realized DataGridRow for target row; matches={matchingRows.Length}, " +
                    $"allRows={string.Join("; ", grid.GetVisualDescendants().OfType<DataGridRow>()
                        .Select(item => $"index={item.Index}, data={item.DataContext?.GetType().Name}"))}.");
                var renderedRow = matchingRows[0];
                var rowTextBlocks = renderedRow.GetVisualDescendants().OfType<TextBlock>().ToArray();
                var matchingTimeTexts = rowTextBlocks
                    .Where(block => block.IsEffectivelyVisible && block.Text == row.TimeText)
                    .Where(block => block.GetVisualAncestors().OfType<DataGridCell>()
                        .Any(cell => ReferenceEquals(cell.DataContext, row)))
                    .ToArray();
                var textBlockDiagnostics = rowTextBlocks.Select(block =>
                {
                    var cellData = string.Join(",", block.GetVisualAncestors().OfType<DataGridCell>()
                        .Select(cell => $"{cell.DataContext?.GetType().Name}:sameRow={ReferenceEquals(cell.DataContext, row)}"));
                    return $"text='{block.Text}', visible={block.IsEffectivelyVisible}, cellData=[{cellData}]";
                });
                Assert.True(matchingTimeTexts.Length == 1,
                    $"Expected one visible normal time TextBlock; row.ShowNormalTime={row.ShowNormalTime}, " +
                    $"rowTime={row.TimeText}, rowTexts=[{string.Join("; ", textBlockDiagnostics)}].");
                var timeText = matchingTimeTexts[0];
                var timeCell = CellContaining(timeText);
                AssertCellInsideGrid(grid, timeCell);
                Assert.Equal(row, timeCell.DataContext);
                Assert.Equal(TextWrapping.NoWrap, timeText.TextWrapping);

                await EditAndCancelAsync(window, grid, row, timeColumn);
                await EditAndCancelAsync(window, grid, row, nameColumn);

                grid.ScrollIntoView(row, framesColumn);
                await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
                var frameValue = Assert.Single(grid.GetVisualDescendants().OfType<FramePresentationView>(),
                    view => Equals(view.Presentation, row.FramePresentation));
                var framesCell = CellContaining(frameValue);
                AssertCellInsideGrid(grid, framesCell);
                var parts = Assert.IsType<FramePresentationParts>(frameValue.Presentation);
                Assert.Equal(
                    string.Concat(parts.SignedIntegerDigits, parts.DecimalPoint, parts.NonRepeatingDigits, parts.RepeatingDigits),
                    parts.PlainNumericText);
                Assert.DoesNotContain(" ", parts.PlainNumericText);
                await EditAndCancelAsync(window, grid, row, framesColumn);
            }

            host.ViewModel.SetFrameOptions(frameRateIndex: 1, roundFrames: false);
            row = host.ViewModel.Rows[0];
            grid.SelectedItem = row;
            host.ViewModel.Expression = "t + 1";
            host.ViewModel.RefreshExpressionPreviewNow();
            Assert.True(host.ViewModel.CanApplyContentPreview, host.ViewModel.ExpressionPreviewText);
            Assert.NotEqual(row.PreviewBeforeTimeText, row.PreviewTimeText);

            foreach (var (width, height) in Viewports)
            {
                window.Width = width;
                window.Height = height;
                await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
                grid.ScrollIntoView(row, timeColumn);
                await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
                var previewRow = Assert.Single(grid.GetVisualDescendants().OfType<DataGridRow>(),
                    item => ReferenceEquals(item.DataContext, row));
                var previewTimeTexts = previewRow.GetVisualDescendants().OfType<TextBlock>();
                var beforeTime = Assert.Single(previewTimeTexts,
                    block => block.IsEffectivelyVisible
                        && block.Text == row.PreviewBeforeTimeText
                        && block.GetVisualAncestors().OfType<DataGridCell>()
                            .Any(cell => ReferenceEquals(cell.DataContext, row)));
                var candidateTime = Assert.Single(previewTimeTexts,
                    block => block.IsEffectivelyVisible
                        && block.Text == row.PreviewTimeText
                        && block.GetVisualAncestors().OfType<DataGridCell>()
                            .Any(cell => ReferenceEquals(cell.DataContext, row)));
                Assert.Equal(TextWrapping.NoWrap, beforeTime.TextWrapping);
                Assert.Equal(TextWrapping.NoWrap, candidateTime.TextWrapping);
                var timeCell = CellContaining(beforeTime);
                Assert.Same(timeCell, CellContaining(candidateTime));
                AssertCellInsideGrid(grid, timeCell);

                grid.ScrollIntoView(row, framesColumn);
                await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
                var previewFrameViews = grid.GetVisualDescendants().OfType<FramePresentationView>()
                    .Where(view => Equals(view.Presentation, row.PreviewBeforeFramePresentation)
                        || Equals(view.Presentation, row.PreviewCandidateFramePresentation))
                    .ToArray();
                Assert.NotEmpty(previewFrameViews);
                var beforeFrame = previewFrameViews.First(
                    view => Equals(view.Presentation, row.PreviewBeforeFramePresentation));
                var framesCell = CellContaining(beforeFrame);
                AssertCellInsideGrid(grid, framesCell);
                Assert.All(previewFrameViews, view => Assert.Same(framesCell, CellContaining(view)));
                var previewParts = previewFrameViews
                    .Select(view => view.Presentation)
                    .OfType<FramePresentationParts>()
                    .ToArray();
                Assert.Contains(previewParts, parts => parts.PlainNumericText == row.PreviewBeforeFramePresentation!.PlainNumericText);
                Assert.Contains(previewParts, parts => parts.PlainNumericText == row.PreviewCandidateFramePresentation!.PlainNumericText);
                Assert.All(previewParts, parts => Assert.DoesNotContain(" ", parts.PlainNumericText));
            }
        }
        finally
        {
            await MainWindowHeadlessTestHost.CloseWindowAsync(window);
        }
    }

    private static async Task EditAndCancelAsync(
        Window window,
        DataGrid grid,
        ChapterRowViewModel row,
        DataGridColumn column)
    {
        var originalValue = column.Tag?.ToString() switch
        {
            ChapterGridColumnIds.Time => row.TimeText,
            ChapterGridColumnIds.Name => row.Name,
            ChapterGridColumnIds.Frames => row.FramesInfo,
            _ => throw new InvalidOperationException($"Unexpected editable grid column '{column.Tag}'.")
        };
        grid.ScrollIntoView(row, column);
        grid.SelectedItem = row;
        grid.CurrentColumn = column;
        grid.Focus();
        window.KeyPress(Key.F2, RawInputModifiers.None, PhysicalKey.F2, string.Empty);
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
        var editor = Assert.Single(grid.GetVisualDescendants().OfType<TextBox>(), textBox => textBox.Classes.Contains("gridEditor"));
        Assert.InRange(editor.Bounds.Width, 1, column.ActualWidth + 1);
        Assert.True(editor.Bounds.Height > 0);
        AssertCellInsideGrid(grid, CellContaining(editor));
        Assert.Equal(column.Tag?.ToString() switch
        {
            ChapterGridColumnIds.Time => row.TimeText,
            ChapterGridColumnIds.Name => row.Name,
            ChapterGridColumnIds.Frames => row.FramesInfo,
            _ => throw new InvalidOperationException($"Unexpected editable grid column '{column.Tag}'.")
        }, editor.Text);
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, string.Empty);
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
        Assert.DoesNotContain(grid.GetVisualDescendants().OfType<TextBox>(), textBox => textBox.Classes.Contains("gridEditor"));
        var currentValue = column.Tag?.ToString() switch
        {
            ChapterGridColumnIds.Time => row.TimeText,
            ChapterGridColumnIds.Name => row.Name,
            ChapterGridColumnIds.Frames => row.FramesInfo,
            _ => throw new InvalidOperationException($"Unexpected editable grid column '{column.Tag}'.")
        };
        Assert.Equal(originalValue, currentValue);
    }

    private static DataGridCell CellContaining(Control control) =>
        Assert.Single(control.GetVisualAncestors().OfType<DataGridCell>());

    private static void AssertCellInsideGrid(DataGrid grid, DataGridCell cell)
    {
        Assert.True(cell.IsEffectivelyVisible);
        var origin = cell.TranslatePoint(new Point(0, 0), grid);
        Assert.NotNull(origin);
        Assert.InRange(origin.Value.X, -1, grid.Bounds.Width + 1);
        Assert.True(origin.Value.X + cell.Bounds.Width <= grid.Bounds.Width + 1);
        Assert.InRange(origin.Value.Y, -1, grid.Bounds.Height + 1);
        Assert.True(origin.Value.Y + cell.Bounds.Height <= grid.Bounds.Height + 1);
    }
}
