using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ChapterTool.Avalonia.UI.Localization;
using ChapterTool.Avalonia.UI.ViewModels;
using ChapterTool.Avalonia.UI.Views.Controls;
using ChapterTool.Contracts.Shortcuts;
using ChapterTool.Core.Exporting;
using ChapterTool.Core.Importing;
using ChapterTool.Core.Models;

namespace ChapterTool.Avalonia.Headless.Tests.Headless;

[Collection(AvaloniaHeadlessTestCollection.Name)]
public sealed class MainWindowStateHeadlessTests
{
    [AvaloniaTheory]
    [InlineData(320)]
    [InlineData(390)]
    [InlineData(520)]
    public async Task Top_toolbar_controls_remain_reachable_at_narrow_widths(double width)
    {
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.mpls",
            MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Mpls, "00001", "Opening"),
            MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Mpls, "00002", "Ending")));
        host.Window.MinWidth = 320;
        await host.LoadAsync("movie.mpls");
        await host.LayoutAsync(width, 640);

        var toolbar = host.RequiredControl<Grid>("TopToolbarGrid");
        var clipBox = host.RequiredControl<ComboBox>("ClipBox");
        var controls = new Control[]
        {
            host.RequiredControl<SplitButton>("LoadButton"),
            host.RequiredControl<Button>("SaveButton"),
            clipBox,
            host.RequiredControl<CheckBox>("RoundFramesBox"),
            host.RequiredControl<Button>("HistoryButton"),
            host.RequiredControl<Button>("PreviewButton"),
            host.RequiredControl<Button>("RefreshButton"),
            host.RequiredControl<Button>("SettingsButton"),
            host.RequiredControl<ComboBox>("FrameRateBox"),
            host.RequiredControl<Button>("ChangeFpsButton")
        };

        foreach (var control in controls)
        {
            Assert.True(control.IsVisible, $"{control.Name} must remain visible at {width}px.");
            Assert.True(control.Bounds.Width > 0 && control.Bounds.Height > 0,
                $"{control.Name} must have a layout at {width}px.");
            var origin = control.TranslatePoint(default, toolbar);
            Assert.NotNull(origin);
            Assert.InRange(origin.Value.X, 0, toolbar.Bounds.Width - control.Bounds.Width + 1);
            Assert.InRange(origin.Value.Y, 0, toolbar.Bounds.Height - control.Bounds.Height + 1);
        }

        await SelectClipAsync(Key.Down, PhysicalKey.ArrowDown, 1, "Ending");
        await SelectClipAsync(Key.Up, PhysicalKey.ArrowUp, 0, "Opening");

        async Task SelectClipAsync(Key key, PhysicalKey physicalKey, int index, string name)
        {
            var point = clipBox.TranslatePoint(new Point(clipBox.Bounds.Width / 2, clipBox.Bounds.Height / 2), host.Window);
            Assert.NotNull(point);
            host.Window.MouseDown(point.Value, MouseButton.Left);
            host.Window.MouseUp(point.Value, MouseButton.Left);
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);
            Assert.True(clipBox.IsDropDownOpen);
            host.Window.KeyPress(key, RawInputModifiers.None, physicalKey, string.Empty);
            host.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, string.Empty);
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);
            Assert.Equal(index, clipBox.SelectedIndex);
            Assert.Equal(name, Assert.Single(host.ViewModel.Rows).Name);
        }
    }

    [AvaloniaFact]
    public async Task Expression_editor_expansion_resizes_only_the_desktop_window()
    {
        using var host = new MainWindowHeadlessTestHost();
        await host.LayoutAsync(width: 760, height: 600);
        var editor = host.RequiredControl<ExpressionEditor>("ExpressionBox");
        var initialEditorHeight = editor.Bounds.Height;
        var heightBeforeExpansion = host.Window.Height;

        editor.Text = "local offset = 1\nreturn t + offset";
        editor.IsMultilineExpanded = true;
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);

        Assert.True(editor.Bounds.Height > initialEditorHeight);
        Assert.True(host.Window.Height > heightBeforeExpansion);
    }

    [AvaloniaFact]
    public async Task Initial_state_renders_from_view_model_bindings()
    {
        using var host = new MainWindowHeadlessTestHost();

        await host.LayoutAsync();

        var loadButton = host.RequiredControl<SplitButton>("LoadButton");
        var saveButton = host.RequiredControl<Button>("SaveButton");
        Assert.Null(host.MainView.FindControl<Button>("SaveToButton"));
        var clipBox = host.RequiredControl<ComboBox>("ClipBox");
        var chapterGrid = host.RequiredControl<DataGrid>("ChapterGrid");
        var formatBox = host.RequiredControl<ComboBox>("FormatBox");
        var frameRateBox = host.RequiredControl<ComboBox>("FrameRateBox");
        var status = host.RequiredControl<TextBlock>("StatusBlock");
        var progress = host.RequiredControl<ProgressBar>("ProgressBar");

        Assert.True(loadButton.IsVisible);
        Assert.True(saveButton.IsVisible);
        Assert.False(saveButton.IsEnabled);
        Assert.False(clipBox.IsVisible);
        Assert.Empty(chapterGrid.ItemsSource!.Cast<object>());
        Assert.Equal(ChapterExportFormats.IndexOf(ChapterExportFormat.Txt), formatBox.SelectedIndex);
        Assert.Equal(0, frameRateBox.SelectedIndex);
        Assert.Equal(host.ViewModel.StatusText, status.Text);
        Assert.Equal(0, progress.Value);
        Assert.False(progress.IsVisible);
    }

    [AvaloniaFact]
    public async Task Load_action_updates_rendered_path_status_grid_and_options()
    {
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.mpls",
            MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Mpls, "00001", "Opening", "Middle"),
            MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Mpls, "00002", "Alt")));

        await host.LoadAsync("movie.mpls");

        var saveButton = host.RequiredControl<Button>("SaveButton");
        var clipBox = host.RequiredControl<ComboBox>("ClipBox");
        var chapterGrid = host.RequiredControl<DataGrid>("ChapterGrid");
        var frameRateBox = host.RequiredControl<ComboBox>("FrameRateBox");
        var status = host.RequiredControl<TextBlock>("StatusBlock");
        var progress = host.RequiredControl<ProgressBar>("ProgressBar");

        Assert.Equal("movie.mpls", host.ViewModel.CurrentPath);
        Assert.True(saveButton.IsEnabled);
        Assert.True(clipBox.IsVisible);
        Assert.Equal(0, clipBox.SelectedIndex);
        Assert.Equal(2, chapterGrid.ItemsSource!.Cast<object>().Count());
        Assert.Equal(host.ViewModel.SelectedFrameRateIndex, frameRateBox.SelectedIndex);
        Assert.Equal(host.ViewModel.StatusText, status.Text);
        Assert.Equal(1, progress.Value);
        Assert.True(host.ContainsRenderedText("Opening"));
        Assert.True(host.ContainsRenderedText("Middle"));
    }

    [AvaloniaFact]
    public async Task Single_mpls_option_keeps_clip_selector_visible()
    {
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.mpls",
            MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Mpls, "00001.m2ts", "Opening")));

        await host.LoadAsync("movie.mpls");

        var clipBox = host.RequiredControl<ComboBox>("ClipBox");
        Assert.True(clipBox.IsVisible);
        Assert.Equal(0, clipBox.SelectedIndex);
        Assert.Equal("00001.m2ts（1 chapter）", clipBox.SelectionBoxItem?.ToString());
    }

    [AvaloniaFact]
    public async Task Numbering_control_rejects_fractional_and_negative_input()
    {
        using var host = new MainWindowHeadlessTestHost();
        await host.LoadAsync("movie.txt");
        var control = host.RequiredControl<NumericUpDown>("OrderShiftBox");
        var initialHistoryCount = host.ViewModel.HistoryEntries.Count;
        control.Text = "1.5";
        await host.LayoutAsync();
        Assert.Equal(0, host.ViewModel.OrderShift);
        control.Text = "-1";
        await host.LayoutAsync();
        Assert.Equal(0, host.ViewModel.OrderShift);
        control.Text = "2";
        await host.LayoutAsync();
        Assert.Equal(2, host.ViewModel.OrderShift);
        Assert.Equal(initialHistoryCount, host.ViewModel.HistoryEntries.Count);
    }

    [AvaloniaFact]
    public async Task Static_shortcut_settings_event_stays_subscribed_after_reattach()
    {
        using var host = new MainWindowHeadlessTestHost();
        await host.LayoutAsync();
        Assert.True(host.MainView.ShortcutSettingsSubscribed);

        host.Window.Content = null;
        Assert.False(host.MainView.ShortcutSettingsSubscribed);

        host.Window.Content = host.MainView;
        Assert.True(host.MainView.ShortcutSettingsSubscribed);

        using var settings = new SettingsToolViewModel(host.ViewModel.ToolSession.Preferences, host.SettingsStore, host.Localizer, autoLoad: false);
        await settings.LoadAsync(TestContext.Current.CancellationToken);
        settings.ShortcutRows.Single(row => row.ActionId == ShortcutCatalog.SaveId).Gesture = "Ctrl+Alt+7";
        await settings.SaveCommand.ExecuteAsync();

        Assert.Equal("Ctrl+Alt+7", host.ViewModel.SaveShortcutGesture);
        Assert.Equal(ShortcutCatalog.SaveId, host.ViewModel.ActiveShortcutMapping.ActionForGesture("Ctrl+Alt+7"));
    }
}
