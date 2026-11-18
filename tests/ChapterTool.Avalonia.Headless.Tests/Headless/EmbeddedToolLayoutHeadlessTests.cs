using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Avalonia.UI.ViewModels;
using ChapterTool.Avalonia.UI.ViewModels.Tools;
using ChapterTool.Avalonia.UI.Views;
using ChapterTool.Avalonia.UI.Views.Tools;
using ChapterTool.Core.Importing;
using ChapterTool.Core.Models;

namespace ChapterTool.Avalonia.Headless.Tests.Headless;

[Collection(AvaloniaHeadlessTestCollection.Name)]
public sealed class EmbeddedToolLayoutHeadlessTests
{
    [AvaloniaFact]
    public async Task Browser_settings_hide_empty_general_tab_and_open_on_visible_output_settings()
    {
        using var host = new MainWindowHeadlessTestHost();
        var capabilities = new RuntimeCapabilities(
            RuntimeSourceMode.BufferedPortable,
            RuntimeOutputMode.BrowserDownload,
            RuntimeSecondarySurfaceMode.InView,
            CanReadClipboard: true,
            CanWriteClipboard: true,
            CanConfigureExternalTools: false,
            CanRunExternalProcesses: false,
            CanOpenLocalPaths: false)
        {
            CanChangeUiLanguage = false
        };
        using var settings = new SettingsToolViewModel(
            host.ViewModel.ToolSession.Preferences,
            host.SettingsStore,
            host.Localizer,
            capabilities: capabilities,
            autoLoad: false);
        await settings.LoadAsync(TestContext.Current.CancellationToken);

        var presenter = new EmbeddedToolPresenter();
        var mainView = new MainView(host.ViewModel, _ => host.FilePickerService, presenter);
        var window = new Window { Content = mainView };
        var settingsView = new SettingsToolView { DataContext = settings };
        presenter.SetContent(ToolIds.Settings, settingsView, "Tool.Settings.Title", closeCurrent: _ =>
        {
            presenter.SetContent(null, null);
            return ValueTask.CompletedTask;
        });

        try
        {
            window.Show();
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

            var tabs = Assert.IsType<TabControl>(settingsView.FindControl<TabControl>("SettingsTabControl"));
            var general = tabs.ItemsView.OfType<TabItem>().Single(item =>
                AutomationProperties.GetAutomationId(item) == "Settings.Tab.General");
            var output = settingsView.FindControl<ComboBox>("DefaultSaveFormatCombo");
            Assert.False(general.IsVisible);
            Assert.Equal(2, tabs.SelectedIndex);
            Assert.NotNull(output);
            Assert.True(output!.IsEffectivelyVisible);
        }
        finally
        {
            await MainWindowHeadlessTestHost.CloseWindowAsync(window);
        }
    }

    [AvaloniaFact]
    public async Task Real_embedded_settings_surface_fills_frame_and_keeps_header_close_and_footer_reachable()
    {
        using var host = new MainWindowHeadlessTestHost();
        using var settings = new SettingsToolViewModel(
            host.ViewModel.ToolSession.Preferences,
            host.SettingsStore,
            host.Localizer,
            autoLoad: false);
        await settings.LoadAsync(TestContext.Current.CancellationToken);
        settings.SaveDirectory = "initial-draft";

        var presenter = new EmbeddedToolPresenter();
        var view = new MainView(host.ViewModel, _ => host.FilePickerService, presenter);
        var window = new Window { Content = view };
        var settingsView = new SettingsToolView { DataContext = settings };
        presenter.SetContent(ToolIds.Settings, settingsView, "Tool.Settings.Title", closeCurrent: _ =>
        {
            presenter.SetContent(null, null);
            return ValueTask.CompletedTask;
        });
        var sizes = new (double Width, double Height, string Name)[]
        {
            (1160, 760, "wide"),
            (390, 520, "narrow"),
            (520, 360, "short"),
            (320, 240, "narrow-short")
        };

        try
        {
            window.Show();
            foreach (var (width, height, name) in sizes)
            {
                window.Width = width;
                window.Height = height;
                await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

                var frame = Assert.IsType<Border>(view.FindControl<Border>("SecondarySurfaceFrame"));
                var body = Assert.IsType<Border>(view.FindControl<Border>("SecondarySurfaceBody"));
                var title = Assert.IsType<TextBlock>(view.FindControl<TextBlock>("SecondarySurfaceTitle"));
                var close = Assert.IsType<Button>(view.FindControl<Button>("SecondarySurfaceCloseButton"));
                var footer = Assert.IsType<Button>(settingsView.FindControl<Button>("SaveSettingsButton"));
                var tabLabels = settingsView.GetVisualDescendants().OfType<TextBlock>()
                    .Where(block => block.Classes.Contains("tabHeader"))
                    .ToArray();
                var tabControl = Assert.IsType<TabControl>(settingsView.FindControl<TabControl>("SettingsTabControl"));
                var tabStripScroll = Assert.Single(settingsView.GetVisualDescendants().OfType<ScrollViewer>(),
                    scroll => scroll.Name == "SettingsTabStripScroll");
                await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
                Assert.True(frame.IsVisible);
                Assert.True(frame.Bounds.Width > 0 && frame.Bounds.Height > 0);
                Assert.True(frame.Background is SolidColorBrush { Color.A: 255 });
                Assert.True(settingsView.Bounds.Width >= body.Bounds.Width - 1);
                Assert.True(settingsView.Bounds.Height >= body.Bounds.Height - 1);
                Assert.True(settingsView.Bounds.Width <= body.Bounds.Width + 1);
                Assert.True(title.IsEffectivelyVisible && close.IsEffectivelyVisible);
                Assert.True(IsWithinWindow(close, window));
                Assert.Equal(7, tabLabels.Length);
                Assert.All(tabLabels, label => Assert.True(
                    label.Bounds.Width > 0 && label.Bounds.Height > 0,
                    $"Settings tab '{label.Text}' must retain a rendered header at {width}x{height}."));
                if (name == "wide")
                {
                    Assert.All(tabLabels, label => Assert.True(IsWithinWindow(label, window),
                        $"Settings tab '{label.Text}' must fit the wide desktop layout; origin={label.TranslatePoint(new Point(0, 0), window)}; bounds={label.Bounds}; window={window.Bounds}."));
                }
                Assert.True(tabStripScroll.Viewport.Width > 0);
                Assert.True(tabStripScroll.Extent.Width >= tabStripScroll.Viewport.Width);

                Assert.True(tabControl.ItemsView.OfType<TabItem>().First().Focus());
                for (var index = 1; index < tabLabels.Length; index++)
                {
                    window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, string.Empty);
                    await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
                    Assert.Equal(index, tabControl.SelectedIndex);
                    var selectedTab = tabControl.ItemsView.OfType<TabItem>().ElementAt(index);
                    Assert.True(selectedTab.IsSelected);
                    Assert.Same(selectedTab.Content, tabControl.SelectedContent);
                }
                Assert.True(width >= 844 || tabStripScroll.Offset.X > 0,
                    $"Selecting the last settings tab should scroll its header into view at {width}x{height}; offset={tabStripScroll.Offset}; viewport={tabStripScroll.Viewport}; extent={tabStripScroll.Extent}.");
                for (var index = tabLabels.Length - 1; index > 0; index--)
                {
                    window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, string.Empty);
                    await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
                    Assert.Equal(index - 1, tabControl.SelectedIndex);
                    var selectedTab = tabControl.ItemsView.OfType<TabItem>().ElementAt(index - 1);
                    Assert.True(selectedTab.IsSelected);
                    Assert.Same(selectedTab.Content, tabControl.SelectedContent);
                }
                await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
                MainWindowHeadlessTestHost.CaptureRenderedFrame(
                    window,
                    $"artifacts/embedded-tool-layout/settings-{name}.png");

                settings.SaveDirectory = $"draft-{name}";
                await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
                MainWindowHeadlessTestHost.CaptureRenderedFrame(
                    window,
                    $"artifacts/embedded-tool-layout/settings-{name}-footer.png");
                Assert.True(footer.IsEffectivelyVisible);
                var footerOrigin = footer.TranslatePoint(new Point(0, 0), window);
                Assert.True(IsWithinWindow(footer, window),
                    $"Settings footer must stay inside the host viewport. Window={window.Bounds}; frame={frame.Bounds}; body={body.Bounds}; footer={footer.Bounds}; origin={footerOrigin}.");
                footer.Focus();
                Assert.Same(footer, window.FocusManager!.GetFocusedElement());
                await ClickButtonAsync(footer, window);
                Assert.Equal(Array.IndexOf(sizes, (width, height, name)) + 1, host.SettingsStore.Saves);
                await ClickButtonAsync(close, window);
                Assert.False(frame.IsVisible);
                if (name != sizes[^1].Name)
                {
                    presenter.SetContent(ToolIds.Settings, settingsView, "Tool.Settings.Title", closeCurrent: _ =>
                    {
                        presenter.SetContent(null, null);
                        return ValueTask.CompletedTask;
                    });
                    await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
                }
            }
        }
        finally
        {
            await MainWindowHeadlessTestHost.CloseWindowAsync(window);
        }
    }

    [AvaloniaFact]
    public async Task Embedded_expression_surface_keeps_footer_visible_beside_a_long_preview()
    {
        var chapterNames = Enumerable.Range(1, 80).Select(index => $"Chapter {index}").ToArray();
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "many.txt",
            MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Ogm, "many.txt", chapterNames)));
        await host.LoadAsync("many.txt");
        await MainWindowHeadlessTestHost.CloseWindowAsync(host.Window);

        var presenter = new EmbeddedToolPresenter();
        var view = new MainView(host.ViewModel, _ => host.FilePickerService, presenter);
        using var expression = new ExpressionToolViewModel(
            host.ViewModel.ToolSession.Expression,
            host.FilePickerService,
            contentOperations: host.ViewModel.ToolSession.ContentOperations)
        {
            Expression = "t / 2",
            ShowAllChapters = true
        };
        expression.RefreshPreviewNow();
        var expressionView = new ExpressionToolView { DataContext = expression };
        presenter.SetContent(ToolIds.Expression, expressionView, "Tool.Expression.Title");

        var window = new Window { Content = view, Width = 844, Height = 390 };
        try
        {
            window.Show();
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

            var frame = Assert.IsType<Border>(view.FindControl<Border>("SecondarySurfaceFrame"));
            var body = Assert.IsType<Border>(view.FindControl<Border>("SecondarySurfaceBody"));
            var previewRows = Assert.Single(expressionView.GetVisualDescendants().OfType<ItemsControl>(),
                control => AutomationProperties.GetAutomationId(control) == "ExpressionPreviewRows");
            var apply = Assert.Single(expressionView.GetVisualDescendants().OfType<Button>(),
                control => AutomationProperties.GetAutomationId(control) == "Expression.Tool.Apply");

            Assert.True(frame.IsVisible);
            Assert.Equal(80, previewRows.Items.Count);
            Assert.True(expressionView.Bounds.Height <= body.Bounds.Height + 1);
            Assert.True(apply.IsEffectivelyVisible);
            Assert.True(IsWithinWindow(apply, window),
                $"Expression Apply must remain inside the viewport with a long preview. Window={window.Bounds}; frame={frame.Bounds}; body={body.Bounds}; tool={expressionView.Bounds}; apply={apply.Bounds}; origin={apply.TranslatePoint(new Point(0, 0), window)}.");
            MainWindowHeadlessTestHost.CaptureRenderedFrame(
                window,
                "artifacts/embedded-tool-layout/expression-long-preview-844x390.png");
        }
        finally
        {
            await MainWindowHeadlessTestHost.CloseWindowAsync(window);
        }
    }

    [AvaloniaFact]
    public async Task Failed_settings_save_shows_status_and_keeps_the_open_draft()
    {
        using var host = new MainWindowHeadlessTestHost();
        host.SettingsStore.SaveFailure = new IOException("settings storage denied");
        using var settings = new SettingsToolViewModel(
            host.ViewModel.ToolSession.Preferences,
            host.SettingsStore,
            host.Localizer,
            autoLoad: false);
        await settings.LoadAsync(TestContext.Current.CancellationToken);
        var initialBom = settings.EmitBom;
        settings.EmitBom = !initialBom;

        var presenter = new EmbeddedToolPresenter();
        var view = new MainView(host.ViewModel, _ => host.FilePickerService, presenter);
        var window = new Window { Content = view, Width = 844, Height = 520 };
        var settingsView = new SettingsToolView { DataContext = settings };
        presenter.SetContent(ToolIds.Settings, settingsView, "Tool.Settings.Title");
        try
        {
            window.Show();
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
            var save = Assert.IsType<Button>(settingsView.FindControl<Button>("SaveSettingsButton"));
            await ClickButtonAsync(save, window);

            var status = Assert.Single(settingsView.GetVisualDescendants().OfType<TextBlock>(), control =>
                AutomationProperties.GetAutomationId(control) == "Settings.Status");
            Assert.Contains("could not be saved", AutomationProperties.GetName(status), StringComparison.OrdinalIgnoreCase);
            Assert.True(settings.HasUnsavedChanges);
            Assert.Equal(!initialBom, settings.EmitBom);
            Assert.Equal(initialBom, host.SettingsStore.Current.Application.EmitBom);
            Assert.True(status.IsEffectivelyVisible);
            Assert.True(IsWithinWindow(status, window));
        }
        finally
        {
            await MainWindowHeadlessTestHost.CloseWindowAsync(window);
        }
    }

    private static bool IsWithinWindow(Control control, Window window)
    {
        var origin = control.TranslatePoint(new Point(0, 0), window);
        return origin is { } point
            && point.X >= -1
            && point.Y >= -1
            && point.X + control.Bounds.Width <= window.Bounds.Width + 1
            && point.Y + control.Bounds.Height <= window.Bounds.Height + 1;
    }

    private static Task ClickButtonAsync(Button button, Window window) => ClickControlAsync(button, window);

    private static async Task ClickControlAsync(Control control, Window window)
    {
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window);
        Assert.NotNull(point);
        window.MouseDown(point!.Value, MouseButton.Left);
        window.MouseUp(point.Value, MouseButton.Left);
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
    }
}
