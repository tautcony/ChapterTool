using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ChapterTool.Avalonia.UI.ViewModels;
using ChapterTool.Avalonia.UI.Views.Controls;
using ChapterTool.Core.Exporting;
using ChapterTool.Core.Importing;
using ChapterTool.Core.Models;

namespace ChapterTool.Avalonia.Headless.Tests.Headless;

[Collection(AvaloniaHeadlessTestCollection.Name)]
public sealed class MainWindowOptionsHeadlessTests
{
    private static readonly (string Name, double Width, double Height)[] BottomOptionViewports =
    [
        ("phone320", 320, 568),
        ("phone390", 390, 844),
        ("tablet520", 520, 720),
        ("tablet561", 561, 720),
        ("tablet600", 600, 720),
        ("tablet641", 641, 720),
        ("desktop760", 760, 600),
        ("default920", 920, 576),
        ("desktop1024", 1024, 768),
        ("wide1280", 1280, 800),
    ];

    public static TheoryData<string, PreviewState> PreviewCases
    {
        get
        {
            var cases = new TheoryData<string, PreviewState>();
            foreach (var culture in new[] { "en-US", "zh-CN", "ja-JP" })
            {
                foreach (var state in Enum.GetValues<PreviewState>())
                {
                    cases.Add(culture, state);
                }
            }

            return cases;
        }
    }

    public enum PreviewState
    {
        Empty,
        Valid,
        Invalid,
        Pending,
        Stale
    }

    [AvaloniaTheory]
    [MemberData(nameof(PreviewCases))]
    public async Task Preview_actions_follow_document_state_and_discard_preserves_content(string culture, PreviewState state)
    {
        using var host = CreateBottomOptionsHost(culture, state);
        host.Window.MinWidth = 320;
        if (state != PreviewState.Empty)
        {
            await host.LoadAsync("movie.txt");
        }

        host.Localizer.SetCulture(culture);
        await PrepareBottomOptionsStateAsync(host, state);
        var document = host.ViewModel.Workspace.CurrentChapterSet;
        var historyCount = host.ViewModel.HistoryEntries.Count;
        foreach (var viewport in BottomOptionViewports.Reverse())
        {
            await host.LayoutAsync(viewport.Width, viewport.Height);
            AssertPreviewActionReachability(host, state, viewport.Name);
        }

        if (state == PreviewState.Empty)
        {
            Assert.Empty(host.ViewModel.Rows);
            return;
        }

        if (state == PreviewState.Stale)
        {
            await host.ViewModel.RefreshContentPreviewCommand.ExecuteAsync();
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);
            Assert.False(host.ViewModel.CanRefreshContentPreview);
            Assert.True(host.ViewModel.CanApplyContentPreview);
        }

        var cancel = host.RequiredControl<Button>("CancelContentPreviewButton");
        var center = cancel.TranslatePoint(new Point(cancel.Bounds.Width / 2, cancel.Bounds.Height / 2), host.Window);
        Assert.NotNull(center);
        host.Window.MouseDown(center.Value, MouseButton.Left);
        host.Window.MouseUp(center.Value, MouseButton.Left);
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);
        Assert.False(host.ViewModel.IsContentPreviewPending);
        Assert.Same(document, host.ViewModel.Workspace.CurrentChapterSet);
        Assert.Equal(historyCount, host.ViewModel.HistoryEntries.Count);
        Assert.Equal(state == PreviewState.Stale ? "Changed after preview" : "Intro", Assert.Single(host.ViewModel.Rows).Name);
    }

    private static MainWindowHeadlessTestHost CreateBottomOptionsHost(string culture, PreviewState state)
    {
        IReadOnlyList<ChapterImportResult> imports = state == PreviewState.Empty
            ? Array.Empty<ChapterImportResult>()
            : [MainWindowHeadlessTestHost.ImportResult(
                "movie.txt",
                MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Ogm, "movie.txt", "Intro"))];
        return new MainWindowHeadlessTestHost(imports, appSettings: new ChapterTool.Contracts.Configuration.AppSettings(Language: culture));
    }

    private static async Task PrepareBottomOptionsStateAsync(MainWindowHeadlessTestHost host, PreviewState state)
    {
        if (state is PreviewState.Empty)
        {
            return;
        }

        if (state == PreviewState.Pending)
        {
            host.ViewModel.Expression = "t + 1";
            Dispatcher.UIThread.RunJobs(DispatcherPriority.Loaded);
            host.Window.GetLayoutManager()!.ExecuteLayoutPass();
            Assert.True(host.ViewModel.IsContentPreviewPending);
            return;
        }

        host.ViewModel.Expression = state == PreviewState.Invalid ? "t + (" : "t + 1";
        host.ViewModel.RefreshExpressionPreviewNow();
        if (state == PreviewState.Stale)
        {
            var current = host.ViewModel.Workspace.CurrentChapterSet!;
            var changed = current with
            {
                Chapters = current.Chapters.Select(chapter => chapter with { Name = "Changed after preview" }).ToArray(),
            };
            host.ViewModel.Workspace.CommitNonStructuralChapterSetResult(changed, "Exercise stale options preview");
            host.ViewModel.RefreshRowsFromPort();
            host.ViewModel.NotifyStateChanged();
            Assert.True(host.ViewModel.CanRefreshContentPreview);
        }

        await host.LayoutAsync();
    }

    private static void AssertPreviewActionReachability(MainWindowHeadlessTestHost host, PreviewState state, string viewportName)
    {
        var scroll = host.RequiredControl<ScrollViewer>("AdvancedOptionsScroll");
        scroll.Offset = new Vector(scroll.Offset.X, Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height));
        Dispatcher.UIThread.RunJobs(DispatcherPriority.Loaded);
        host.Window.GetLayoutManager()!.ExecuteLayoutPass();

        if (state is PreviewState.Empty)
        {
            Assert.False(host.RequiredControl<Button>("ApplyContentPreviewButton").IsVisible);
            Assert.False(host.RequiredControl<Button>("CancelContentPreviewButton").IsVisible);
            return;
        }

        AssertActionReachable(host.RequiredControl<Button>("ApplyContentPreviewButton"), state == PreviewState.Valid, viewportName, scroll);
        AssertActionReachable(host.RequiredControl<Button>("CancelContentPreviewButton"), true, viewportName, scroll);
        Assert.Equal(state == PreviewState.Stale, host.RequiredControl<Button>("RefreshContentPreviewButton").IsVisible);
    }

    private static void AssertActionReachable(Button button, bool enabled, string viewportName, ScrollViewer scroll)
    {
        Assert.True(button.IsVisible, $"{button.Name} must be visible at {viewportName}.");
        Assert.Equal(enabled, button.IsEnabled);
        var center = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), scroll);
        Assert.NotNull(center);
        Assert.True(new Rect(scroll.Viewport).Contains(center.Value),
            $"{button.Name} cannot be reached after scrolling at {viewportName}.");
    }

    [AvaloniaTheory]
    [InlineData("en-US", "ja-JP", 920, "jpn")]
    [InlineData("ja-JP", "zh-CN", 760, "eng")]
    [InlineData("zh-CN", "en-US", 1280, "zh")]
    public async Task Xml_export_keeps_selected_language_across_resize_and_ui_language_change(
        string culture, string nextCulture, int width, string language)
    {
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.txt",
            MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Ogm, "movie.txt", "Intro")));
        await host.LoadAsync("movie.txt");

        host.Localizer.SetCulture(culture);
        await host.LayoutAsync(width, 600);
        var formatBox = host.RequiredControl<ComboBox>("FormatBox");
        var xmlLanguageGroup = host.RequiredControl<Grid>("XmlLanguageOptionsGroup");
        var xmlLanguageBox = host.RequiredControl<ComboBox>("XmlLanguageBox");
        var chapterNameModeBox = host.RequiredControl<ComboBox>("ChapterNameModeBox");
        var orderShiftBox = host.RequiredControl<NumericUpDown>("OrderShiftBox");
        var expressionBox = host.RequiredControl<ExpressionEditor>("ExpressionBox");
        var frameRateBox = host.RequiredControl<ComboBox>("FrameRateBox");
        var roundFramesBox = host.RequiredControl<CheckBox>("RoundFramesBox");

        formatBox.SelectedIndex = ChapterExportFormats.IndexOf(ChapterExportFormat.Xml);
        await host.LayoutAsync(width, 600);
        Assert.True(xmlLanguageGroup.IsEnabled);

        var codes = host.ViewModel.XmlLanguageOptions.ToList();
        Assert.Contains(language, codes);
        Assert.Equal("und", Assert.IsType<SelectorDisplayOption>(xmlLanguageBox.SelectedItem).MainText);
        var point = xmlLanguageBox.TranslatePoint(new Point(xmlLanguageBox.Bounds.Width / 2, xmlLanguageBox.Bounds.Height / 2), host.Window);
        Assert.NotNull(point);
        host.Window.MouseDown(point.Value, MouseButton.Left);
        host.Window.MouseUp(point.Value, MouseButton.Left);
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);
        Assert.True(xmlLanguageBox.IsDropDownOpen);
        for (var i = 0; i < codes.IndexOf(language); i++)
        {
            host.Window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, string.Empty);
        }

        host.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, string.Empty);
        await host.LayoutAsync(width, 600);
        MainWindowHeadlessTestHost.CaptureRenderedFrame(host.Window, $"artifacts/main-layout/xml-{culture}-{width}.png");
        Assert.Equal(language, Assert.IsType<SelectorDisplayOption>(xmlLanguageBox.SelectedItem).MainText);
        host.Localizer.SetCulture(nextCulture);
        await host.LayoutAsync(width == 1280 ? 760 : 1280, 600);
        Assert.Equal(language, Assert.IsType<SelectorDisplayOption>(xmlLanguageBox.SelectedItem).MainText);
        Assert.Equal("Intro", Assert.Single(host.ViewModel.Rows).Name);
        xmlLanguageBox.SelectedIndex = codes.IndexOf("und");
        Assert.Equal("und", host.ViewModel.XmlLanguage);
        xmlLanguageBox.SelectedIndex = codes.IndexOf(language);

        chapterNameModeBox.SelectedIndex = 1;
        orderShiftBox.Value = 2;
        expressionBox.Text = "t + 1";
        frameRateBox.SelectedIndex = 3;
        roundFramesBox.IsChecked = false;
        Assert.Equal("00:00:00.000", host.ViewModel.Rows[0].TimeText);
        host.ViewModel.RefreshExpressionPreviewNow();
        Assert.True(host.ViewModel.CanApplyContentPreview);
        Assert.Equal("00:00:00.000", host.ViewModel.Rows[0].TimeText);
        await host.ViewModel.CancelContentPreviewCommand.ExecuteAsync();
        await host.ViewModel.PreviewContentOptionsCommand.ExecuteAsync();
        await host.ViewModel.ApplyContentPreviewCommand.ExecuteAsync();
        await host.ViewModel.SaveCommand.ExecuteAsync("out");
        await host.LayoutAsync(width, 600);

        Assert.Equal(1, host.SaveService.Calls);
        Assert.NotNull(host.SaveService.LastOptions);
        Assert.Equal(ChapterExportFormat.Xml, host.SaveService.LastOptions.Format);
        Assert.Equal(language, host.SaveService.LastOptions.XmlLanguage);
        Assert.Equal(Path.GetFullPath("out"), host.SaveService.LastDirectory);
        Assert.NotNull(host.SaveService.LastInfo);
        Assert.Equal(3, host.SaveService.LastInfo.Chapters[0].DisplayNumber);
        Assert.Equal("Chapter 01", host.SaveService.LastInfo.Chapters[0].Name);
        Assert.Equal(TimeSpan.Zero, host.SaveService.LastInfo.Chapters[0].StartTime);

        formatBox.SelectedIndex = ChapterExportFormats.IndexOf(ChapterExportFormat.Txt);
        await host.LayoutAsync(width, 600);
        Assert.False(xmlLanguageGroup.IsEnabled);
    }
}
