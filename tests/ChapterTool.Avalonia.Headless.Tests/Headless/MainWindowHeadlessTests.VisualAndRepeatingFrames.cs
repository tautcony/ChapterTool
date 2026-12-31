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

public sealed partial class MainWindowHeadlessTests
{
    [AvaloniaFact]
    public async Task Inline_preview_default_wide_and_narrow_screenshots_are_captured()
    {
        var sizes = new (string Name, double Width, double Height)[]
        {
            ("default", 760, 600),
            ("wide", 1280, 800),
            ("narrow", 760, 520)
        };
        foreach (var (name, width, height) in sizes)
        {
            using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
                "movie.txt",
                MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Ogm, "movie.txt", [
                    .. Enumerable.Range(1, 20)
                        .Select(index => $"Chapter {index:D2} · A longer preview title")
                ])));
            await host.LoadAsync("movie.txt");
            await host.LayoutAsync(width, height);
            MainWindowHeadlessTestHost.CaptureRenderedFrame(
                host.Window,
                $"artifacts/compact-content-preview-review/normal-{name}.png");

            host.ViewModel.Expression = "t + 1";
            host.ViewModel.RefreshExpressionPreviewNow();
            await host.LayoutAsync(width, height);
            Assert.True(host.ViewModel.CanApplyContentPreview);
            Assert.True(host.ContainsRenderedText("00:00:01.000"));
            if (width <= 860)
            {
                var renderedRows = host.RequiredControl<DataGrid>("ChapterGrid")
                    .GetVisualDescendants()
                    .OfType<DataGridRow>()
                    .Where(static row => row is { IsVisible: true, Bounds.Height: > 0 })
                    .ToArray();
                Assert.NotEmpty(renderedRows);
                Assert.All(renderedRows, row => Assert.InRange(row.Bounds.Height, 0, 56));
            }
            MainWindowHeadlessTestHost.CaptureRenderedFrame(
                host.Window,
                $"artifacts/compact-content-preview-review/preview-{name}.png");

            await host.ViewModel.ApplyContentPreviewCommand.ExecuteAsync();
            await host.LayoutAsync(width, height);
            Assert.False(host.ViewModel.IsChapterGridReadOnly);
            Assert.False(host.ViewModel.IsInlineCandidateVisible);
            Assert.Equal(host.Localizer.GetString("Grid.Time"), host.RequiredControl<DataGrid>("ChapterGrid").Columns[1].Header);
            Assert.Equal("00:00:01.000", host.ViewModel.Rows[0].TimeText);
            MainWindowHeadlessTestHost.CaptureRenderedFrame(
                host.Window,
                $"artifacts/compact-content-preview-review/applied-{name}.png");
        }

        foreach (var (name, width, height) in sizes)
        {
            using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
                "movie.txt",
                new ChapterImportEntry("movie.txt", "movie.txt", new ChapterSet(
                    "movie.txt",
                    "movie.txt",
                    ChapterImportFormat.Ogm,
                    FrameRateValue.Approximate(24000m / 1001m),
                    TimeSpan.Zero,
                    [
                        .. Enumerable.Range(0, 20)
                            .Select(index => new Chapter(
                                index + 1,
                                index switch
                                {
                                    0 => TimeSpan.Zero,
                                    1 => TimeSpan.FromMilliseconds(348557),
                                    2 => TimeSpan.FromMilliseconds(599600),
                                    _ => TimeSpan.FromSeconds(600 + 60 * (index - 3))
                                },
                                $"第 {index + 1:D2} 章 · 较长的预览标题"))
                    ]))));
            await host.LoadAsync("movie.txt");
            host.Localizer.SetCulture("zh-CN");
            host.ViewModel.FrameAccuracyTolerance = 0.01m;
            host.ViewModel.SetFrameOptions(frameRateIndex: 1, roundFrames: true);
            host.ViewModel.RefreshRowsFromPort();
            host.ViewModel.Expression = "t + 1";
            host.ViewModel.RefreshExpressionPreviewNow();
            await host.LayoutAsync(width, height);
            var grid = host.RequiredControl<DataGrid>("ChapterGrid");
            Assert.Equal(host.Localizer.GetString("Grid.Time"), grid.Columns[1].Header);
            Assert.False(host.ContainsRenderedText("原"));
            Assert.False(host.ContainsRenderedText("预览"));
            Assert.Null(host.Window.FindControl<Control>("ContentPreviewSummary"));
            Assert.Null(host.Window.FindControl<Control>("ContentPreviewDetailsButton"));
            Assert.Equal("00:05:48.557", host.ViewModel.Rows[1].PreviewBeforeTimeText);
            Assert.Equal("00:05:49.557", host.ViewModel.Rows[1].PreviewTimeText);
            Assert.Equal("8357", host.ViewModel.Rows[1].PreviewBeforeFrames);
            Assert.Equal("8381", host.ViewModel.Rows[1].PreviewFrames);
            var renderedRows = host.RequiredControl<DataGrid>("ChapterGrid")
                .GetVisualDescendants()
                .OfType<DataGridRow>()
                .Where(static row => row is { IsVisible: true, Bounds.Height: > 0 })
                .ToArray();
            Assert.NotEmpty(renderedRows);
            Assert.All(renderedRows, row => Assert.InRange(row.Bounds.Height, 0, 56));
            MainWindowHeadlessTestHost.CaptureRenderedFrame(
                host.Window,
                $"artifacts/compact-content-preview-review/preview-zh-{name}.png");
        }

        using (var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
                   "movie.txt",
                   MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Ogm, "movie.txt", [
                       .. Enumerable.Range(1, 20)
                           .Select(index => $"Chapter {index:D2} · Long title")
                   ]))))
        {
            await host.LoadAsync("movie.txt");
            host.Localizer.SetCulture("ja-JP");
            foreach (var (_, width, height) in sizes)
            {
                await host.LayoutAsync(width, height);
            }
        }

        using (var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
                   "movie.txt",
                   MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Ogm, "movie.txt", "Opening", "Middle", "Ending"))))
        {
            var themeService = new ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService();
            var application = Application.Current!;
            var themeResourceKeys = ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.ImportedThemeColorKeys
                .Concat([
                    ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameNeutralBrushKey,
                    ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameAccurateBrushKey,
                    ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameInexactBrushKey,
                    ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.DiagnosticErrorBrushKey,
                    ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.LogInformationBrushKey,
                    ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.LogWarningBrushKey,
                    ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.LogErrorBrushKey,
                    "ChapterTool.FontSize.Small",
                    "ChapterTool.FontSize.Default",
                    "ChapterTool.FontSize.Large"
                ])
                .ToArray();
            var originalResources = themeResourceKeys.ToDictionary(key => key, key => application.Resources[key]);
            var originalThemeVariant = application.RequestedThemeVariant;
            try
            {
                await host.LoadAsync("movie.txt");
                host.ViewModel.Expression = "t + 1";
                host.ViewModel.RefreshExpressionPreviewNow();
                themeService.Apply(new Contracts.Configuration.ThemeSettings("ayu-dark"));
                await host.LayoutAsync(760, 600);
                Assert.Equal("Dark", Application.Current!.RequestedThemeVariant?.ToString());
                Assert.True(host.ViewModel.CanApplyContentPreview);
                Assert.True(host.ContainsRenderedText("00:00:01.000"));
                MainWindowHeadlessTestHost.CaptureRenderedFrame(
                    host.Window,
                    "artifacts/compact-content-preview-review/preview-dark.png");

                themeService.Apply(Contracts.Configuration.ThemeSettings.Default);
                Application.Current!.Resources["ChapterTool.FontSize.Small"] = 16d;
                Application.Current.Resources["ChapterTool.FontSize.Default"] = 18d;
                Application.Current.Resources["ChapterTool.FontSize.Large"] = 20d;
                await host.LayoutAsync(760, 600);
                Assert.True(host.ViewModel.CanApplyContentPreview);
                var enlargedCandidate = host.RequiredControl<DataGrid>("ChapterGrid")
                    .GetVisualDescendants()
                    .OfType<TextBlock>()
                    .FirstOrDefault(block => block is { Text: "00:00:01.000", FontSize: >= 18 });
                Assert.NotNull(enlargedCandidate);
                var statusBar = host.RequiredControl<Border>("StatusBar");
                var logButton = host.RequiredControl<Button>("LogButton");
                var logButtonOrigin = logButton.TranslatePoint(new Point(0, 0), statusBar);
                Assert.NotNull(logButtonOrigin);
                Assert.True(logButtonOrigin.Value.X >= 0);
                Assert.True(logButtonOrigin.Value.Y >= 0);
                Assert.True(logButtonOrigin.Value.X + logButton.Bounds.Width <= statusBar.Bounds.Width);
                Assert.True(logButtonOrigin.Value.Y + logButton.Bounds.Height <= statusBar.Bounds.Height);
                MainWindowHeadlessTestHost.CaptureRenderedFrame(
                    host.Window,
                    "artifacts/compact-content-preview-review/preview-large-font.png");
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
    }

    [AvaloniaFact]
    public async Task Saved_cycle_display_is_active_when_the_window_loads_an_exact_rate_source()
    {
        var exactRate = new ChapterFrameRate(24000, 1001);
        var info = new ChapterSet("movie.mpls", "movie.mpls", ChapterImportFormat.Mpls,
            FrameRateValue.Rational(exactRate), TimeSpan.FromMilliseconds(52094),
            [
                new Chapter(1, TimeSpan.Zero, "Opening"),
                new Chapter(2, TimeSpan.FromMilliseconds(52094), "Later")
            ]);
        var settings = new Contracts.Configuration.AppSettings(
            Language: "en-US",
            FrameDisplayMode: "full-precision",
            ShowRepeatingFrameDecimals: true);
        using var host = new MainWindowHeadlessTestHost(
            MainWindowHeadlessTestHost.ImportResult("movie.mpls", new ChapterImportEntry("movie.mpls", "movie.mpls", info)),
            appSettings: settings);

        await host.MainView.InitializeAsync();
        await host.LoadAsync("movie.mpls");

        Assert.False(host.RequiredControl<CheckBox>("RoundFramesBox").IsChecked);
        Assert.Equal(Core.Editing.FrameDisplayMode.FullPrecision, host.ViewModel.EditingOptions.FrameDisplay);
        Assert.Equal(exactRate, host.ViewModel.EffectiveFrameRateOption.Rate.RationalRate);
        Assert.Equal("006993", host.ViewModel.Rows[1].FramePresentation?.RepeatingDigits);
    }

    [AvaloniaFact]
    public async Task Repeating_frame_layout_screenshots_cover_themes_widths_and_large_text()
    {
        var info = new ChapterSet("movie.txt", "movie.txt", ChapterImportFormat.Ogm,
            FrameRateValue.Approximate(24000m / 1001m), TimeSpan.FromTicks(520_942_000),
            [
                new Chapter(1, TimeSpan.FromTicks(520_940_000), "Original frame value"),
                new Chapter(2, TimeSpan.FromTicks(520_942_000), "Candidate frame value")
            ]);
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.txt", new ChapterImportEntry("movie.txt", "movie.txt", info)));
        await host.LoadAsync("movie.txt");
        host.ViewModel.SetFrameOptions(frameRateIndex: 1, roundFrames: false);
        host.ViewModel.Expression = "t + 0.0002";
        host.ViewModel.RefreshExpressionPreviewNow();

        var sizes = new (string Name, double Width, double Height)[]
        {
            ("default", 760, 600),
            ("wide", 1280, 800),
            ("narrow", 760, 520)
        };
        var application = Application.Current!;
        var themeService = new ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService();
        var originalTheme = application.RequestedThemeVariant;
        var fontKeys = new[] { "ChapterTool.FontSize.Small", "ChapterTool.FontSize.Default", "ChapterTool.FontSize.Large" };
        var originalFonts = fontKeys.ToDictionary(key => key, key => application.Resources[key]);
        try
        {
            var row = host.ViewModel.Rows[0];
            foreach (var (themeName, theme) in new[]
                     {
                         ("light", Contracts.Configuration.ThemeSettings.Default),
                         ("dark", new Contracts.Configuration.ThemeSettings("ayu-dark"))
                     })
            {
                themeService.Apply(theme);
                foreach (var (name, width, height) in sizes)
                {
                    await host.LayoutAsync(width, height);
                    Assert.Equal("006993", row.PreviewBeforeFramePresentation?.RepeatingDigits);
                    Assert.Equal("117882", row.PreviewCandidateFramePresentation?.RepeatingDigits);
                    AssertFrameDigitsAreContinuous(host, row);
                    MainWindowHeadlessTestHost.CaptureRenderedFrame(host.Window,
                        $"artifacts/compact-repeating-frame-decimals/{themeName}-{name}.png");
                }
            }

            themeService.Apply(Contracts.Configuration.ThemeSettings.Default);
            application.Resources["ChapterTool.FontSize.Small"] = 18d;
            application.Resources["ChapterTool.FontSize.Default"] = 20d;
            application.Resources["ChapterTool.FontSize.Large"] = 22d;
            foreach (var (name, width, height) in sizes)
            {
                await host.LayoutAsync(width, height);
                MainWindowHeadlessTestHost.CaptureRenderedFrame(host.Window,
                    $"artifacts/compact-repeating-frame-decimals/large-text-{name}.png");
            }

            var roundFramesBox = host.RequiredControl<CheckBox>("RoundFramesBox");
            var previewText = host.ViewModel.ExpressionPreviewText;
            Assert.False(host.ViewModel.RoundFrames);
            Assert.True(host.ViewModel.CanApplyContentPreview);
            roundFramesBox.IsChecked = true;
            await host.LayoutAsync();

            Assert.True(host.ViewModel.RoundFrames);
            Assert.True(host.ViewModel.IsContentPreviewPending);
            Assert.True(host.ViewModel.IsInlineCandidateVisible);
            Assert.True(host.ViewModel.CanApplyContentPreview, host.ViewModel.ExpressionPreviewText);
            Assert.Equal(previewText, host.ViewModel.ExpressionPreviewText);
            Assert.True(row.HasPreviewFramesChange);
        }
        finally
        {
            foreach (var (key, value) in originalFonts)
            {
                application.Resources[key] = value;
            }

            application.RequestedThemeVariant = originalTheme;
        }
    }

    [AvaloniaFact]
    public async Task Division_expression_keeps_repeating_frame_marks_inside_both_preview_rows()
    {
        var exactRate = new ChapterFrameRate(24000, 1001);
        var info = new ChapterSet("movie.txt", "movie.txt", ChapterImportFormat.Ogm,
            FrameRateValue.Rational(exactRate), TimeSpan.FromTicks(2_900_400_000),
            [
                new Chapter(1, TimeSpan.Zero, "Opening"),
                new Chapter(2, TimeSpan.FromTicks(1_999_910_000), "First division"),
                new Chapter(3, TimeSpan.FromTicks(2_900_400_000), "Second division")
            ]);
        var settings = new Contracts.Configuration.AppSettings(
            Language: "en-US",
            FrameDisplayMode: "full-precision",
            ShowRepeatingFrameDecimals: true);
        using var host = new MainWindowHeadlessTestHost(
            MainWindowHeadlessTestHost.ImportResult("movie.txt", new ChapterImportEntry("movie.txt", "movie.txt", info)),
            appSettings: settings);

        await host.LoadAsync("movie.txt");
        host.ViewModel.SetFrameOptions(frameRateIndex: 1, roundFrames: false);
        host.ViewModel.Expression = "t / 3";
        host.ViewModel.RefreshExpressionPreviewNow();
        await host.LayoutAsync(760, 520);

        var row = host.ViewModel.Rows[1];
        Assert.Equal("989010", row.PreviewBeforeFramePresentation?.RepeatingDigits);
        Assert.Equal("3296", row.PreviewCandidateFramePresentation?.NonRepeatingDigits);
        Assert.Equal("711288", row.PreviewCandidateFramePresentation?.RepeatingDigits);
        AssertFrameDigitsAreContinuous(host, row);
        MainWindowHeadlessTestHost.CaptureRenderedFrame(host.Window,
            "artifacts/compact-repeating-frame-decimals/expression-t-divided-by-three.png");
    }

    private static void AssertFrameDigitsAreContinuous(
        MainWindowHeadlessTestHost host,
        UI.ViewModels.ChapterRowViewModel row)
    {
        var renderedRow = host.RequiredControl<DataGrid>("ChapterGrid")
            .GetVisualDescendants()
            .OfType<DataGridRow>()
            .Single(item => ReferenceEquals(item.DataContext, row));
        var frameValues = renderedRow.GetVisualDescendants()
            .OfType<FramePresentationView>()
            .Where(view => view is { IsVisible: true, Bounds: { Width: > 0, Height: > 0 } }
                && view.Classes.Contains("framePreview"))
            .ToArray();

        Assert.NotEmpty(frameValues);
        foreach (var frameValue in frameValues)
        {
            Assert.Contains(frameValue.HorizontalAlignment,
                new[] { HorizontalAlignment.Center, HorizontalAlignment.Stretch });
            var frameParts = frameValue.FindControl<StackPanel>("FrameParts")!;
            Assert.Equal(HorizontalAlignment.Center, frameParts.HorizontalAlignment);
            Assert.Equal(frameParts.Bounds.Height, frameValue.Bounds.Height);
            var presentation = Assert.IsType<FramePresentationParts>(frameValue.Presentation);
            Assert.DoesNotContain(" ", presentation.SignedIntegerDigits + presentation.DecimalPoint
                + presentation.NonRepeatingDigits + presentation.RepeatingDigits);
            var repeatingGroup = frameValue.FindControl<Grid>("RepeatingDigitsGroup")!;
            Assert.True(repeatingGroup.IsVisible);
            var overline = frameValue.FindControl<Border>("RepeatingDigitsOverline")!;
            var repeatingDigits = frameValue.FindControl<TextBlock>("RepeatingDigitsText")!;
            Assert.True(overline.Bounds.Width > 0);
            Assert.True(overline.Bounds.Height > 0);
            Assert.Equal(0, overline.Bounds.Top);
            Assert.True(overline.Bounds.Bottom <= repeatingGroup.Bounds.Height);
            Assert.True(repeatingDigits.Bounds.Top >= 0);
            Assert.Equal(-2, Assert.IsType<TranslateTransform>(overline.RenderTransform).Y);
        }

        var frameCell = frameValues[0].GetVisualAncestors().OfType<DataGridCell>().First();
        var frameArrows = frameCell.GetVisualDescendants().OfType<Control>()
            .Where(control => control.GetType().Name == "Icon" && control.IsVisible && control.Width >= 14)
            .ToArray();
        Assert.NotEmpty(frameArrows);
        Assert.All(frameArrows, frameArrow => Assert.True(frameArrow.Width >= 14));

        if (row.IsNarrowPreviewLayout)
        {
            var narrowPreview = frameCell.GetVisualDescendants().OfType<Grid>()
                .Where(grid => grid.RowDefinitions.Count > 1)
                .Single(grid => grid.GetVisualDescendants().OfType<FramePresentationView>()
                    .Count(static view => view.Classes.Contains("framePreview")) == 2);
            Assert.Equal(2, narrowPreview.RowDefinitions.Count);
            var narrowValues = narrowPreview.GetVisualDescendants().OfType<FramePresentationView>()
                .Where(static view => view.Classes.Contains("framePreview"))
                .ToArray();
            var candidateRow = Assert.Single(narrowPreview.GetVisualDescendants().OfType<Grid>(),
                grid => Grid.GetRow(grid) == 1 && grid.Children.OfType<FramePresentationView>()
                    .Any(static view => view.Classes.Contains("framePreview")));
            var candidate = Assert.Single(narrowValues, value => ReferenceEquals(value.Parent, candidateRow));
            var narrowArrow = Assert.Single(narrowPreview.GetVisualDescendants().OfType<Control>(),
                control => control.GetType().Name == "Icon" && control.IsVisible && control.Width >= 14);
            Assert.Contains(narrowArrow, candidateRow.GetVisualDescendants());
            Assert.True(HorizontalGap(narrowArrow, candidate, narrowPreview) > 5);
        }
    }

    private static void AssertTimeAndFramePreviewRowsAligned(
        MainWindowHeadlessTestHost host,
        UI.ViewModels.ChapterRowViewModel row)
    {
        var renderedRow = host.RequiredControl<DataGrid>("ChapterGrid")
            .GetVisualDescendants()
            .OfType<DataGridRow>()
            .Single(item => ReferenceEquals(item.DataContext, row));
        var timePreview = renderedRow.GetVisualDescendants().OfType<Grid>()
            .Single(grid => grid.IsVisible && grid.RowDefinitions.Count == 2
                && grid.GetVisualDescendants().OfType<TextBlock>().Any(block =>
                    block is { IsVisible: true, Bounds: { Width: > 0, Height: > 0 } }
                    && block.Text == row.PreviewBeforeTimeText));
        var framePreview = renderedRow.GetVisualDescendants().OfType<Grid>()
            .Single(grid => grid.IsVisible && grid.RowDefinitions.Count == 2
                && grid.GetVisualDescendants().OfType<FramePresentationView>()
                    .Count(static view => view.Classes.Contains("framePreview")) == 2);
        var timeBefore = Assert.Single(timePreview.GetVisualDescendants().OfType<TextBlock>(),
            block => block is { IsVisible: true, Bounds: { Width: > 0, Height: > 0 } }
                && block.Text == row.PreviewBeforeTimeText);
        var timeCandidate = Assert.Single(timePreview.GetVisualDescendants().OfType<TextBlock>(),
            block => block is { IsVisible: true, Bounds: { Width: > 0, Height: > 0 } }
                && block.Text == row.PreviewTimeText);
        var frameValues = framePreview.GetVisualDescendants().OfType<FramePresentationView>()
            .Where(static view => view.Classes.Contains("framePreview"))
            .ToArray();
        var frameCandidateRow = Assert.Single(framePreview.GetVisualDescendants().OfType<Grid>(),
            grid => Grid.GetRow(grid) == 1 && grid.GetVisualDescendants().OfType<FramePresentationView>()
                .Any(static view => view.Classes.Contains("framePreview")));
        var frameBefore = Assert.Single(frameValues, value => Grid.GetRow(value) == 0
            && !value.GetVisualAncestors().Contains(frameCandidateRow));
        var frameCandidate = Assert.Single(frameValues, value => value.GetVisualAncestors().Contains(frameCandidateRow));
        var timeCell = timeBefore.GetVisualAncestors().OfType<DataGridCell>().First();
        var frameCell = frameBefore.GetVisualAncestors().OfType<DataGridCell>().First();
        var timeArrow = Assert.Single(timePreview.GetVisualDescendants().OfType<Control>(),
            control => control.GetType().Name == "Icon" && control.IsVisible);
        var timeArrowPosition = timeArrow.TranslatePoint(new Point(0, 0), timeCell);
        Assert.NotNull(timeArrowPosition);
        Assert.True(timeArrow.Width >= 14);
        Assert.InRange(timeArrowPosition.Value.X, 3, timeCell.Bounds.Width - timeArrow.Bounds.Width);
        Assert.InRange(timeArrowPosition.Value.X, 0, timeCell.Bounds.Width / 3);
        var candidateLeft = timeCandidate.TranslatePoint(new Point(0, 0), timeCell);
        var beforeLeft = timeBefore.TranslatePoint(new Point(0, 0), timeCell);
        Assert.NotNull(candidateLeft);
        Assert.NotNull(beforeLeft);
        Assert.InRange(Math.Abs(candidateLeft.Value.X - beforeLeft.Value.X), 0, 1);
        Assert.InRange(Math.Abs(CenterX(timeBefore, timeCell) - CenterX(timeCell, timeCell)), 0, 1);
        Assert.InRange(Math.Abs(CenterX(timeCandidate, timeCell) - CenterX(timeCell, timeCell)), 0, 1);
        var frameArrow = Assert.Single(framePreview.GetVisualDescendants().OfType<Control>(),
            control => control.GetType().Name == "Icon" && control.IsVisible);
        Assert.True(HorizontalGap(frameArrow, frameCandidate, frameCell) > 5);
        var frameArrowPosition = frameArrow.TranslatePoint(new Point(0, 0), frameCell);
        Assert.NotNull(frameArrowPosition);
        Assert.InRange(frameArrowPosition.Value.X, 3, frameCell.Bounds.Width / 3);
        Assert.InRange(Math.Abs(CenterX(frameCandidate, frameCell) - CenterX(frameCell, frameCell)), 0, 1);
        var timeBeforeCenter = CenterY(timeBefore, renderedRow);
        var timeCandidateCenter = CenterY(timeCandidate, renderedRow);
        var frameBeforeCenter = CenterY(frameBefore, renderedRow);
        var frameCandidateCenter = CenterY(frameCandidate, renderedRow);

        Assert.InRange(Math.Abs(CenterY(timePreview, timeCell) - CenterY(timeCell, timeCell)), 0, 1);
        Assert.InRange(Math.Abs(CenterY(framePreview, frameCell) - CenterY(frameCell, frameCell)), 0, 1);
        Assert.InRange(Math.Abs(timeBeforeCenter - frameBeforeCenter), 0, 1);
        Assert.InRange(Math.Abs(timeCandidateCenter - frameCandidateCenter), 0, 1);
        Assert.InRange(Math.Abs((timeCandidateCenter - timeBeforeCenter)
            - (frameCandidateCenter - frameBeforeCenter)), 0, 1);
    }

    private static void AssertWideTimeAndFramePreviewGroups(
        MainWindowHeadlessTestHost host,
        UI.ViewModels.ChapterRowViewModel row)
    {
        var renderedRow = host.RequiredControl<DataGrid>("ChapterGrid")
            .GetVisualDescendants()
            .OfType<DataGridRow>()
            .Single(item => ReferenceEquals(item.DataContext, row));
        var timeCell = renderedRow.GetVisualDescendants().OfType<DataGridCell>()
            .Single(cell => cell.GetVisualDescendants().OfType<TextBlock>()
                .Any(block => block.Text == row.PreviewBeforeTimeText));
        var timeGroup = timeCell.GetVisualDescendants().OfType<StackPanel>()
            .Single(panel => panel.IsVisible && panel.Orientation == Orientation.Horizontal
                && panel.GetVisualDescendants().OfType<TextBlock>().Any(block => block.Text == row.PreviewBeforeTimeText));
        var frameGroup = renderedRow.GetVisualDescendants().OfType<StackPanel>()
            .Single(panel => panel.IsVisible && panel.Orientation == Orientation.Horizontal
                && panel.GetVisualDescendants().OfType<FramePresentationView>()
                    .Count(static view => view.Classes.Contains("framePreview")) == 2);
        var frameCell = frameGroup.GetVisualAncestors().OfType<DataGridCell>().First();
        Assert.Equal(timeGroup.Spacing, frameGroup.Spacing);
        Assert.Equal(HorizontalAlignment.Center, timeGroup.HorizontalAlignment);
        Assert.Equal(HorizontalAlignment.Center, frameGroup.HorizontalAlignment);
        Assert.InRange(Math.Abs(CenterX(timeGroup, timeCell) - CenterX(timeCell, timeCell)), 0, 1);
        Assert.InRange(Math.Abs(CenterX(frameGroup, frameCell) - CenterX(frameCell, frameCell)), 0, 1);
    }

    private static double CenterY(Control control, Control relativeTo)
    {
        var position = control.TranslatePoint(new Point(0, control.Bounds.Height / 2), relativeTo);
        Assert.NotNull(position);
        return position.Value.Y;
    }

    private static double CenterX(Control control, Control relativeTo)
    {
        var position = control.TranslatePoint(new Point(control.Bounds.Width / 2, 0), relativeTo);
        Assert.NotNull(position);
        return position.Value.X;
    }

    private static double HorizontalGap(Control left, Control right, Control relativeTo)
    {
        var leftRight = left.TranslatePoint(new Point(left.Bounds.Width, 0), relativeTo);
        var rightLeft = right.TranslatePoint(new Point(0, 0), relativeTo);
        Assert.NotNull(leftRight);
        Assert.NotNull(rightLeft);
        return rightLeft.Value.X - leftRight.Value.X;
    }

    private static void AssertFramePreviewColor(
        MainWindowHeadlessTestHost host,
        UI.ViewModels.ChapterRowViewModel row,
        string text,
        string brushKey)
    {
        Assert.Contains(text, new[] { row.PreviewBeforeFrames, row.PreviewFrames });
        var renderedRow = host.RequiredControl<DataGrid>("ChapterGrid")
            .GetVisualDescendants()
            .OfType<DataGridRow>()
            .Single(item => ReferenceEquals(item.DataContext, row));
        var accuracyClass = brushKey switch
        {
            ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameAccurateBrushKey => "frameAccurate",
            ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameInexactBrushKey => "frameInexact",
            ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameNeutralBrushKey => "frameNeutral",
            _ => throw new ArgumentOutOfRangeException(nameof(brushKey))
        };
        var frameTexts = renderedRow.GetVisualDescendants().OfType<FramePresentationView>()
            .Where(
                view => view is { IsVisible: true, Bounds: { Width: > 0, Height: > 0 } }
                     && view.Classes.Contains("framePreview") && view.Classes.Contains(accuracyClass))
            .ToArray();
        Assert.NotEmpty(frameTexts);
        var expectedBrush = Assert.IsType<SolidColorBrush>(Application.Current!.Resources[brushKey]);
        Assert.All(frameTexts, frameText =>
        {
            var actualBrush = Assert.IsType<SolidColorBrush>(frameText.Foreground);
            Assert.Equal(expectedBrush.Color, actualBrush.Color);
            var renderedDigits = frameText.GetVisualDescendants().OfType<TextBlock>().ToArray();
            Assert.NotEmpty(renderedDigits);
            Assert.All(renderedDigits, digit =>
            {
                var digitBrush = Assert.IsType<SolidColorBrush>(digit.Foreground);
                Assert.Equal(expectedBrush.Color, digitBrush.Color);
            });
        });
    }

    private static void AssertNormalFrameColor(
        MainWindowHeadlessTestHost host,
        UI.ViewModels.ChapterRowViewModel row,
        string text,
        string brushKey)
    {
        Assert.Equal(row.FramesInfo, text);
        var renderedRow = host.RequiredControl<DataGrid>("ChapterGrid")
            .GetVisualDescendants()
            .OfType<DataGridRow>()
            .Single(item => ReferenceEquals(item.DataContext, row));
        var accuracyClass = brushKey switch
        {
            ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameAccurateBrushKey => "frameAccurate",
            ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameInexactBrushKey => "frameInexact",
            ChapterTool.Avalonia.UI.PlatformPorts.AvaloniaThemeApplicationService.FrameNeutralBrushKey => "frameNeutral",
            _ => throw new ArgumentOutOfRangeException(nameof(brushKey))
        };
        var frameTexts = renderedRow.GetVisualDescendants().OfType<FramePresentationView>()
            .Where(view => view is { IsVisible: true, Bounds: { Width: > 0, Height: > 0 } }
                && view.Classes.Contains("frameText") && !view.Classes.Contains("framePreview")
                && view.Classes.Contains(accuracyClass))
            .ToArray();
        Assert.NotEmpty(frameTexts);
        Assert.All(frameTexts, frameText =>
        {
            Assert.Equal(HorizontalAlignment.Stretch, frameText.HorizontalAlignment);
            Assert.Equal(HorizontalAlignment.Center, frameText.FindControl<StackPanel>("FrameParts")!.HorizontalAlignment);
        });
        var expectedBrush = Assert.IsType<SolidColorBrush>(Application.Current!.Resources[brushKey]);
        Assert.All(frameTexts, frameText =>
        {
            var actualBrush = Assert.IsType<SolidColorBrush>(frameText.Foreground);
            Assert.Equal(expectedBrush.Color, actualBrush.Color);
            var renderedDigits = frameText.GetVisualDescendants().OfType<TextBlock>().ToArray();
            Assert.NotEmpty(renderedDigits);
            Assert.All(renderedDigits, digit =>
            {
                var digitBrush = Assert.IsType<SolidColorBrush>(digit.Foreground);
                Assert.Equal(expectedBrush.Color, digitBrush.Color);
            });
        });
    }
}
