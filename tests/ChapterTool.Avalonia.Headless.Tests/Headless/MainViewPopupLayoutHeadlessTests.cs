using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Avalonia.UI.Views;

namespace ChapterTool.Avalonia.Headless.Tests.Headless;

[Collection(AvaloniaHeadlessTestCollection.Name)]
public sealed class MainViewPopupLayoutHeadlessTests
{
    [AvaloniaFact]
    public async Task Chapter_grid_context_menu_surface_and_expression_row_share_canvas_coordinates()
    {
        using var host = new MainWindowHeadlessTestHost();
        var view = new MainView(host.ViewModel, _ => host.FilePickerService, new EmbeddedToolPresenter());
        var window = new Window { Content = view, Width = 759, Height = 640 };

        try
        {
            window.Show();
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

            var grid = Assert.IsType<DataGrid>(view.FindControl<DataGrid>("ChapterGrid"));
            var menu = Assert.IsType<ContextMenu>(grid.ContextMenu);
            menu.Open(grid);
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

            Assert.True(menu.IsOpen);
            Assert.Equal("ChapterGrid.ContextMenu", AutomationProperties.GetAutomationId(menu));
            var menuItems = Enumerable.Range(0, menu.ItemCount)
                .Select(menu.ContainerFromIndex)
                .OfType<MenuItem>()
                .Where(static item => item.IsEffectivelyVisible)
                .ToArray();
            var expressionItem = Assert.Single(menuItems, item =>
                AutomationProperties.GetAutomationId(item) == "Expression.Tool.Open");
            Assert.True(expressionItem.IsEffectivelyVisible);

            var popupRoot = Assert.IsAssignableFrom<TopLevel>(TopLevel.GetTopLevel(expressionItem));
            var rowBounds = ProjectToWindow(expressionItem, window);
            Rect menuBounds;
            if (ReferenceEquals(popupRoot, TopLevel.GetTopLevel(window)))
            {
                menuBounds = menuItems
                    .Select(item => ProjectToWindow(item, window))
                    .Aggregate(static (current, next) => current.Union(next));
            }
            else
            {
                var popupTopLeft = window.PointToClient(popupRoot.PointToScreen(new Point(0, 0)));
                menuBounds = new Rect(popupTopLeft, popupRoot.Bounds.Size);
            }

            Assert.True(menuBounds.Width > 0 && menuBounds.Height > 0);
            Assert.True(rowBounds.X >= menuBounds.X);
            Assert.True(rowBounds.Y >= menuBounds.Y);
            Assert.True(rowBounds.Right <= menuBounds.Right + 1);
            Assert.True(rowBounds.Bottom <= menuBounds.Bottom + 1);
            Assert.True(rowBounds.Right <= window.Bounds.Width);
            Assert.True(rowBounds.Bottom <= window.Bounds.Height);
        }
        finally
        {
            await MainWindowHeadlessTestHost.CloseWindowAsync(window);
        }
    }

    [AvaloniaTheory]
    [InlineData(320, 240)]
    [InlineData(390, 320)]
    [InlineData(760, 520)]
    public async Task Session_replacement_prompt_stays_in_view_and_cancel_button_is_reachable(double width, double height)
    {
        using var host = new MainWindowHeadlessTestHost();
        var presenter = new EmbeddedToolPresenter();
        var view = new MainView(
            host.ViewModel,
            _ => host.FilePickerService,
            presenter,
            useInViewSessionReplacement: true);
        var window = new Window { Content = view, Width = width, Height = height };

        try
        {
            window.Show();
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
            await host.ViewModel.LoadCommand.ExecuteAsync("movie.txt");
            var loadButton = Assert.IsType<SplitButton>(view.FindControl<SplitButton>("LoadButton"));
            loadButton.Focus();

            var replacement = host.ViewModel.LoadCommand.ExecuteAsync("replacement.txt").AsTask();
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

            var overlay = Assert.IsType<Border>(view.FindControl<Border>("SessionReplacementOverlay"));
            var scroll = Assert.Single(overlay.GetVisualDescendants().OfType<ScrollViewer>());
            var card = Assert.Single(scroll.GetVisualDescendants().OfType<Border>());
            var cancel = Assert.IsType<Button>(view.FindControl<Button>("SessionReplacementCancelButton"));
            Assert.True(overlay.IsVisible);
            Assert.InRange(card.Bounds.Width, 0, width - 1);
            Assert.True(card.Bounds.Height > 0);

            scroll.Offset = new Vector(0, scroll.Extent.Height);
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
            await ClickButtonAsync(cancel, window);
            await replacement;

            Assert.False(overlay.IsVisible);
            Assert.Same(loadButton, window.FocusManager!.GetFocusedElement());
        }
        finally
        {
            await MainWindowHeadlessTestHost.CloseWindowAsync(window);
        }
    }

    [AvaloniaTheory]
    [InlineData(SettingsCloseAction.Save, "SettingsCloseSaveButton")]
    [InlineData(SettingsCloseAction.Discard, "SettingsCloseDiscardButton")]
    [InlineData(SettingsCloseAction.Cancel, "SettingsCloseCancelButton")]
    public async Task Settings_close_prompt_wraps_actions_and_keeps_each_button_reachable(
        SettingsCloseAction action,
        string buttonName)
    {
        using var host = new MainWindowHeadlessTestHost();
        var confirmation = new InViewSettingsCloseConfirmationPort();
        var view = new MainView(
            host.ViewModel,
            _ => host.FilePickerService,
            new EmbeddedToolPresenter(),
            settingsCloseConfirmation: confirmation);
        var window = new Window { Content = view, Width = 320, Height = 240 };

        try
        {
            window.Show();
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

            var confirmationTask = confirmation.ConfirmCloseAsync(
                new SettingsCloseRequest(ToolIds.Settings),
                TestContext.Current.CancellationToken).AsTask();
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

            var overlay = Assert.IsType<Border>(view.FindControl<Border>("SettingsCloseConfirmationOverlay"));
            var scroll = Assert.Single(overlay.GetVisualDescendants().OfType<ScrollViewer>());
            var button = Assert.IsType<Button>(view.FindControl<Button>(buttonName));
            Assert.True(overlay.IsVisible);

            if (buttonName == "SettingsCloseCancelButton")
            {
                scroll.Offset = new Vector(0, scroll.Extent.Height);
                await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
            }
            else
            {
                scroll.Offset = new Vector(0, 0);
                await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
            }

            await ClickButtonAsync(button, window);
            Assert.Equal(action, (await confirmationTask).Action);
            Assert.False(overlay.IsVisible);
        }
        finally
        {
            await MainWindowHeadlessTestHost.CloseWindowAsync(window);
        }
    }

    private static async Task ClickButtonAsync(Button button, Window window)
    {
        Assert.True(button.IsEffectivelyVisible);
        var point = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window);
        Assert.NotNull(point);
        Assert.InRange(point!.Value.X, 0, window.Bounds.Width);
        Assert.InRange(point.Value.Y, 0, window.Bounds.Height);
        window.MouseDown(point.Value, MouseButton.Left);
        window.MouseUp(point.Value, MouseButton.Left);
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
    }

    private static Rect ProjectToWindow(Control control, Window window)
    {
        var topLeft = window.PointToClient(control.PointToScreen(control.Bounds.TopLeft));
        return new Rect(topLeft, control.Bounds.Size);
    }
}
