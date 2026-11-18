using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using ChapterTool.Avalonia.UI.Localization;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Avalonia.UI.ViewModels;
using ChapterTool.Avalonia.UI.ViewModels.Tools;
using ChapterTool.Avalonia.UI.Views;
using ChapterTool.Avalonia.UI.Views.Tools;
using ChapterTool.Core.Session;

namespace ChapterTool.Avalonia.Headless.Tests.Headless;

[Collection(AvaloniaHeadlessTestCollection.Name)]
public sealed class EmbeddedPresenterHeadlessTests
{
    [AvaloniaFact]
    public async Task Explicit_presenter_controls_embedded_content_visibility()
    {
        using var host = new MainWindowHeadlessTestHost();
        var presenter = new EmbeddedToolPresenter();
        var view = new MainView(host.ViewModel, _ => host.FilePickerService, presenter);
        var window = new Window { Content = view, Width = 736, Height = 576 };

        try
        {
            window.Show();
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
            var contentHost = view.FindControl<ContentControl>("SecondarySurface")
                ?? throw new InvalidOperationException("The embedded content host was not created.");

            Assert.False(contentHost.IsVisible);

            var content = new Border { DataContext = new object() };
            presenter.SetContent(ToolIds.Settings, content);
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

            Assert.True(contentHost.IsVisible);
            Assert.Same(content, contentHost.Content);

            presenter.SetContent(null, null);
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
            Assert.False(contentHost.IsVisible);
            Assert.Null(contentHost.Content);
        }
        finally
        {
            await MainWindowHeadlessTestHost.CloseWindowAsync(window);
        }
    }

    [AvaloniaFact]
    public async Task Embedded_tool_frame_is_opaque_and_inner_tool_scroll_remains_reachable_at_wide_narrow_and_short_sizes()
    {
        using var host = new MainWindowHeadlessTestHost();
        var presenter = new EmbeddedToolPresenter();
        var view = new MainView(host.ViewModel, _ => host.FilePickerService, presenter);
        var window = new Window { Content = view, Width = 1160, Height = 760 };
        var sizes = new (double Width, double Height, ToolId Id, string TitleKey)[]
        {
            (1160, 760, ToolIds.Preview, "Tool.Preview.Title"),
            (540, 620, ToolIds.Settings, "Tool.Settings.Title"),
            (900, 420, ToolIds.Preview, "Tool.Preview.Title")
        };

        try
        {
            window.Show();
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

            foreach (var (width, height, id, titleKey) in sizes)
            {
                window.Width = width;
                window.Height = height;
                await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
                var content = CreateTallContent();
                presenter.SetContent(id, content, titleKey, closeCurrent: _ =>
                {
                    presenter.SetContent(null, null);
                    return ValueTask.CompletedTask;
                });
                await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

                var frame = Assert.IsType<Border>(view.FindControl<Border>("SecondarySurfaceFrame"));
                var body = Assert.IsType<Border>(view.FindControl<Border>("SecondarySurfaceBody"));
                var innerScroll = Assert.IsType<ScrollViewer>(content);
                var title = Assert.IsType<TextBlock>(view.FindControl<TextBlock>("SecondarySurfaceTitle"));
                var close = Assert.IsType<Button>(view.FindControl<Button>("SecondarySurfaceCloseButton"));
                Assert.True(frame.IsVisible);
                Assert.True(frame.Bounds.Width > 0 && frame.Bounds.Height > 0);
                Assert.Equal(host.Localizer.GetString(titleKey), title.Text);
                Assert.True(frame.Background is SolidColorBrush { Color.A: 255 });

                var grid = Assert.IsType<DataGrid>(view.FindControl<DataGrid>("ChapterGrid"));
                var frameOrigin = frame.TranslatePoint(new Point(0, 0), view);
                var gridOrigin = grid.TranslatePoint(new Point(0, 0), view);
                Assert.NotNull(frameOrigin);
                Assert.NotNull(gridOrigin);
                Assert.True(frameOrigin!.Value.X <= gridOrigin!.Value.X);
                Assert.True(frameOrigin.Value.Y <= gridOrigin.Value.Y);
                Assert.True(frameOrigin.Value.X + frame.Bounds.Width >= gridOrigin.Value.X + grid.Bounds.Width - 1);
                Assert.True(frameOrigin.Value.Y + frame.Bounds.Height >= gridOrigin.Value.Y + grid.Bounds.Height - 1);
                Assert.True(content.Bounds.Height <= body.Bounds.Height + 1);
                Assert.True(innerScroll.Extent.Height > innerScroll.Viewport.Height);

                innerScroll.Offset = new Vector(0, innerScroll.Extent.Height);
                await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
                var footer = Assert.Single(innerScroll.GetVisualDescendants().OfType<Button>(), button => button.Name == "EmbeddedFooter");
                Assert.True(footer.IsEffectivelyVisible);
                Assert.True(IsWithinWindow(footer, window));

                var closePoint = close.TranslatePoint(new Point(close.Bounds.Width / 2, close.Bounds.Height / 2), window);
                Assert.NotNull(closePoint);
                Assert.True(close.IsEffectivelyVisible);
                Assert.True(IsWithinWindow(close, window));
                window.MouseDown(closePoint!.Value, MouseButton.Left);
                window.MouseUp(closePoint.Value, MouseButton.Left);
                await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
                Assert.False(frame.IsVisible);
                Assert.Null(presenter.Content);
            }
        }
        finally
        {
            await MainWindowHeadlessTestHost.CloseWindowAsync(window);
        }
    }

    [AvaloniaFact]
    public async Task Embedded_modal_contains_focus_and_blocks_background_commands_and_drops()
    {
        using var host = new MainWindowHeadlessTestHost();
        await host.ViewModel.LoadCommand.ExecuteAsync("movie.txt");
        var presenter = new EmbeddedToolPresenter();
        var picker = new DropCountingFilePicker();
        var view = new MainView(host.ViewModel, _ => picker, presenter);
        var window = new Window { Content = view, Width = 900, Height = 640 };
        var input = new TextBox { Name = "ModalInput", Width = 220 };
        var action = new Button { Name = "ModalAction", Content = "Apply" };
        var content = new StackPanel
        {
            Spacing = 8,
            Children = { input, action }
        };

        try
        {
            window.Show();
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
            var opener = Assert.IsType<Button>(view.FindControl<Button>("PreviewButton"));
            opener.Focus();
            Assert.Same(opener, window.FocusManager!.GetFocusedElement());
            presenter.SetContent(ToolIds.Expression, content, "Tool.Expression.Title", isModal: true, closeCurrent: _ =>
            {
                presenter.SetContent(null, null);
                return ValueTask.CompletedTask;
            });
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

            var frame = Assert.IsType<Border>(view.FindControl<Border>("SecondarySurfaceFrame"));
            Assert.False(Assert.IsType<Border>(view.FindControl<Border>("StatusBar")).IsHitTestVisible);
            var tabStops = frame.GetVisualDescendants().OfType<Control>()
                .Where(static control => control.IsTabStop && control.Focusable && control.IsEffectivelyVisible && control.IsEffectivelyEnabled)
                .ToArray();
            Assert.NotEmpty(tabStops);
            Assert.Contains(tabStops, control => ReferenceEquals(control, window.FocusManager!.GetFocusedElement()));

            foreach (var focusStep in tabStops)
            {
                window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, string.Empty);
                await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
                var focused = Assert.IsAssignableFrom<Control>(window.FocusManager!.GetFocusedElement());
                Assert.Contains(tabStops, control => ReferenceEquals(control, focused));
            }

            tabStops[0].Focus();
            window.KeyPress(Key.Tab, RawInputModifiers.Shift, PhysicalKey.Tab, string.Empty);
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
            Assert.Same(tabStops[^1], window.FocusManager!.GetFocusedElement());

            input.Focus();
            window.KeyTextInput("abc");
            window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, string.Empty);
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
            Assert.Equal("ab", input.Text);

            window.KeyPress(Key.S, RawInputModifiers.Control, PhysicalKey.S, "s");
            window.KeyPress(Key.O, RawInputModifiers.Control, PhysicalKey.O, "o");
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
            Assert.Equal(0, host.SaveService.Calls);
            Assert.Equal(0, picker.SourcePickCount);
            Assert.Equal("ab", input.Text);

            var drop = new DragEventArgs(DragDrop.DropEvent, new DataTransfer(), view, new Point(0, 0), KeyModifiers.None);
            view.RaiseEvent(drop);
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
            Assert.True(drop.Handled);
            Assert.Equal(0, picker.DropConversionCount);

            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, string.Empty);
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
            Assert.Null(presenter.Content);
            Assert.Same(opener, window.FocusManager!.GetFocusedElement());
            Assert.True(Assert.IsType<Border>(view.FindControl<Border>("StatusBar")).IsHitTestVisible);
        }
        finally
        {
            await MainWindowHeadlessTestHost.CloseWindowAsync(window);
        }
    }

    [AvaloniaFact]
    public async Task Embedded_modal_returns_focus_to_the_pointer_opener()
    {
        using var host = new MainWindowHeadlessTestHost();
        var presenter = new EmbeddedToolPresenter();
        var view = new MainView(host.ViewModel, _ => host.FilePickerService, presenter);
        var window = new Window { Content = view, Width = 900, Height = 640 };
        try
        {
            window.Show();
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
            var opener = Assert.IsType<Button>(view.FindControl<Button>("SettingsButton"));
            var point = opener.TranslatePoint(new Point(opener.Bounds.Width / 2, opener.Bounds.Height / 2), window);
            Assert.NotNull(point);
            window.MouseDown(point!.Value, MouseButton.Left);
            window.MouseUp(point.Value, MouseButton.Left);

            var otherControl = Assert.IsType<Button>(view.FindControl<Button>("PreviewButton"));
            otherControl.Focus();
            var content = new Button { Name = "ModalAction", Content = "Apply" };
            presenter.SetContent(ToolIds.Expression, content, "Tool.Expression.Title", isModal: true, closeCurrent: _ =>
            {
                presenter.SetContent(null, null);
                return ValueTask.CompletedTask;
            });
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, string.Empty);
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

            Assert.Same(opener, window.FocusManager!.GetFocusedElement());
        }
        finally
        {
            await MainWindowHeadlessTestHost.CloseWindowAsync(window);
        }
    }

    [AvaloniaFact]
    public async Task Nonmodal_settings_tool_closes_on_escape_and_returns_focus_to_its_opener()
    {
        using var host = new MainWindowHeadlessTestHost();
        var presenter = new EmbeddedToolPresenter();
        var view = new MainView(host.ViewModel, _ => host.FilePickerService, presenter);
        var window = new Window { Content = view, Width = 900, Height = 640 };
        try
        {
            window.Show();
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

            var opener = Assert.IsType<Button>(view.FindControl<Button>("SettingsButton"));
            var point = opener.TranslatePoint(new Point(opener.Bounds.Width / 2, opener.Bounds.Height / 2), window);
            Assert.NotNull(point);
            window.MouseDown(point!.Value, MouseButton.Left);
            window.MouseUp(point.Value, MouseButton.Left);

            presenter.SetContent(
                ToolIds.Settings,
                new Border { Child = new TextBlock { Text = "Settings" } },
                "Tool.Settings.Title",
                closeCurrent: _ =>
                {
                    presenter.SetContent(null, null);
                    return ValueTask.CompletedTask;
                });
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

            var close = Assert.IsType<Button>(view.FindControl<Button>("SecondarySurfaceCloseButton"));
            Assert.Same(close, window.FocusManager!.GetFocusedElement());

            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, string.Empty);
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

            Assert.Null(presenter.Content);
            Assert.Same(opener, window.FocusManager!.GetFocusedElement());
        }
        finally
        {
            await MainWindowHeadlessTestHost.CloseWindowAsync(window);
        }
    }

    [AvaloniaFact]
    public async Task Embedded_expression_apply_commits_and_closes_then_cancel_discards_candidate()
    {
        using var app = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.txt",
            MainWindowHeadlessTestHost.Entry(ChapterTool.Core.Models.ChapterImportFormat.Ogm, "movie.txt", "Intro", "End")));
        await app.LoadAsync("movie.txt");
        var presenter = new EmbeddedToolPresenter();
        ExpressionToolViewModel? expression = null;
        var descriptor = new ToolDescriptor(
            ToolIds.Expression,
            "Tool.Expression.Title",
            new ToolSizeConstraints(),
            ToolRefreshPolicy.Reuse,
            context =>
            {
                expression = new ExpressionToolViewModel(
                    context.Session.Expression,
                    contentOperations: context.Session.ContentOperations,
                    closeTool: context.CloseTool);
                return new ExpressionToolView { DataContext = expression };
            },
            IsModal: true);
        using var embeddedHost = new EmbeddedAuxiliaryToolHost(
            new ToolCatalog([descriptor]),
            presenter,
            request => new ToolCreationContext(
                request.Session,
                request.Localizer,
                null!,
                null!,
                null!,
                null!,
                null!,
                null!,
                null!,
                string.Empty,
                null!,
                null!,
                CloseTool: request.CloseTool));
        var request = new AuxiliaryToolRequest(
            app.ViewModel.ToolSession,
            app.Localizer,
            new RuntimeCapabilities(
                RuntimeSourceMode.LocalPath,
                RuntimeOutputMode.Directory,
                RuntimeSecondarySurfaceMode.InView,
                CanReadClipboard: false,
                CanWriteClipboard: false,
                CanConfigureExternalTools: false,
                CanRunExternalProcesses: false,
                CanOpenLocalPaths: false));
        var view = new MainView(app.ViewModel, _ => app.FilePickerService, presenter);
        var window = new Window { Content = view, Width = 1000, Height = 680 };

        try
        {
            window.Show();
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
            await embeddedHost.OpenAsync(ToolIds.Expression, request, CancellationToken.None);
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

            expression!.Expression = "t / 2";
            expression.RefreshPreviewNow();
            Assert.True(expression.CanApplyPreview);
            await expression.ConfirmApplyCommand.ExecuteAsync();
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

            Assert.Equal("00:00:05.000", app.ViewModel.Rows[1].TimeText);
            Assert.Null(presenter.Content);
            Assert.Null(presenter.ToolId);

            await embeddedHost.OpenAsync(ToolIds.Expression, request, CancellationToken.None);
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
            expression = Assert.IsType<ExpressionToolViewModel>(presenter.Content!.DataContext);
            expression.Expression = "t / 3";
            expression.RefreshPreviewNow();
            Assert.True(expression.CanApplyPreview);
            await expression.CancelPreviewCommand.ExecuteAsync();
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
            Assert.Null(presenter.Content);
            Assert.Equal("00:00:05.000", app.ViewModel.Rows[1].TimeText);
        }
        finally
        {
            await MainWindowHeadlessTestHost.CloseWindowAsync(window);
        }
    }

    [AvaloniaFact]
    public async Task Cancelled_session_replacement_keeps_embedded_surface_and_tool_draft()
    {
        using var host = new MainWindowHeadlessTestHost(
        [
            MainWindowHeadlessTestHost.ImportResult("first.txt", MainWindowHeadlessTestHost.Entry(ChapterTool.Core.Models.ChapterImportFormat.Ogm, "first.txt", "First")),
            MainWindowHeadlessTestHost.ImportResult("second.txt", MainWindowHeadlessTestHost.Entry(ChapterTool.Core.Models.ChapterImportFormat.Ogm, "second.txt", "Second"))
        ]);
        await host.ViewModel.LoadCommand.ExecuteAsync("first.txt");
        await host.ViewModel.EditNameCommand.ExecuteAsync(new ChapterTool.Avalonia.UI.ViewModels.ChapterCellEdit(0, "Keep this document edit"));
        await host.ViewModel.PreviewContentOptionsCommand.ExecuteAsync();
        var presenter = new EmbeddedToolPresenter();
        var view = new MainView(host.ViewModel, _ => host.FilePickerService, presenter);
        var window = new Window { Content = view, Width = 900, Height = 620 };
        var input = new TextBox { Text = "Keep this tool draft" };
        var surface = new Border { DataContext = new object(), Child = input };
        presenter.SetContent(ToolIds.Preview, surface, "Tool.Preview.Title");
        SessionReplacementRequest? requested = null;

        try
        {
            window.Show();
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
            host.ViewModel.SessionReplacementConfirmation = (request, _) =>
            {
                requested = request;
                return ValueTask.FromResult(new SessionReplacementResult(SessionReplacementAction.Cancel));
            };

            await host.ViewModel.LoadCommand.ExecuteAsync("second.txt");
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

            Assert.Equal("second.txt", requested!.SourceName);
            Assert.True(requested.HasHistory);
            Assert.True(requested.HasPendingContentPreview);
            Assert.True(requested.HasUnexportedContent);
            Assert.Equal("first.txt", host.ViewModel.CurrentPath);
            Assert.Equal("Keep this document edit", host.ViewModel.Rows[0].Name);
            Assert.True(host.ViewModel.IsContentPreviewPending);
            Assert.Same(surface, presenter.Content);
            Assert.Equal("Keep this tool draft", input.Text);
        }
        finally
        {
            await MainWindowHeadlessTestHost.CloseWindowAsync(window);
        }
    }

    [AvaloniaTheory]
    [InlineData(SettingsCloseAction.Save, false, false, 1)]
    [InlineData(SettingsCloseAction.Discard, false, false, 0)]
    [InlineData(SettingsCloseAction.Cancel, false, true, 0)]
    [InlineData(SettingsCloseAction.Save, true, true, 1)]
    public async Task Embedded_settings_close_decisions_preserve_surface_on_cancel_or_failed_save(
        SettingsCloseAction action,
        bool failSave,
        bool expectSurfaceOpen,
        int expectedSaveCount)
    {
        using var app = new MainWindowHeadlessTestHost();
        app.SettingsStore.SaveFailure = failSave ? new IOException("save failed") : null;
        using var settings = new SettingsToolViewModel(
            app.ViewModel.ToolSession.Preferences,
            app.SettingsStore,
            app.Localizer,
            autoLoad: false);
        settings.SaveDirectory = "draft-output";
        var presenter = new EmbeddedToolPresenter();
        var confirmation = new FixedSettingsCloseConfirmation(action);
        var descriptor = new ToolDescriptor(
            ToolIds.Settings,
            "Tool.Settings.Title",
            new ToolSizeConstraints(),
            ToolRefreshPolicy.Reuse,
            _ => new SettingsToolView { DataContext = settings },
            RequiresCloseConfirmation: true);
        using var embeddedHost = new EmbeddedAuxiliaryToolHost(
            new ToolCatalog([descriptor]),
            presenter,
            _ => null!,
            confirmation);
        var request = new AuxiliaryToolRequest(
            app.ViewModel.ToolSession,
            app.Localizer,
            new RuntimeCapabilities(
                RuntimeSourceMode.LocalPath,
                RuntimeOutputMode.Directory,
                RuntimeSecondarySurfaceMode.InView,
                CanReadClipboard: false,
                CanWriteClipboard: false,
                CanConfigureExternalTools: false,
                CanRunExternalProcesses: false,
                CanOpenLocalPaths: false));
        var view = new MainView(app.ViewModel, _ => app.FilePickerService, presenter);
        var window = new Window { Content = view, Width = 1000, Height = 680 };

        try
        {
            window.Show();
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
            await embeddedHost.OpenAsync(ToolIds.Settings, request, CancellationToken.None);
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);
            var activeSurface = presenter.Content;
            var close = Assert.IsType<Button>(view.FindControl<Button>("SecondarySurfaceCloseButton"));
            var closePoint = close.TranslatePoint(new Point(close.Bounds.Width / 2, close.Bounds.Height / 2), window);
            Assert.NotNull(closePoint);
            window.MouseDown(closePoint!.Value, MouseButton.Left);
            window.MouseUp(closePoint.Value, MouseButton.Left);
            await MainWindowHeadlessTestHost.ExecuteLayoutAsync(window);

            Assert.Equal(1, confirmation.Calls);
            Assert.Equal(ToolIds.Settings, confirmation.LastRequest!.ToolId);
            Assert.Equal(expectedSaveCount, app.SettingsStore.Saves);
            Assert.Equal(expectSurfaceOpen, presenter.Content is not null);
            if (expectSurfaceOpen)
            {
                Assert.Same(activeSurface, presenter.Content);
                Assert.Equal(ToolIds.Settings, presenter.ToolId);
                Assert.Equal(Path.GetFullPath("draft-output"), settings.SaveDirectory);
                Assert.True(settings.HasUnsavedChanges);
                if (failSave)
                {
                    Assert.NotNull(settings.SaveCommand.ExecutionError);
                }
            }
            else
            {
                Assert.Null(presenter.ToolId);
                Assert.False(settings.HasUnsavedChanges);
            }
        }
        finally
        {
            await MainWindowHeadlessTestHost.CloseWindowAsync(window);
        }
    }

    private static ScrollViewer CreateTallContent() => new()
    {
        Content = new StackPanel
        {
            Children =
            {
                new Border { Height = 760 },
                new Button { Name = "EmbeddedFooter", Content = "Save" }
            }
        }
    };

    private static bool IsWithinWindow(Control control, Window window)
    {
        var origin = control.TranslatePoint(new Point(0, 0), window);
        return origin is { } point
            && point.X >= 0
            && point.Y >= 0
            && point.X + control.Bounds.Width <= window.ClientSize.Width + 1
            && point.Y + control.Bounds.Height <= window.ClientSize.Height + 1;
    }

    private sealed class DropCountingFilePicker : IFilePickerService
    {
        public int SourcePickCount { get; private set; }

        public int DropConversionCount { get; private set; }

        public ValueTask<string?> PickSourceAsync(CancellationToken cancellationToken)
        {
            SourcePickCount++;
            return ValueTask.FromResult<string?>(null);
        }

        public ValueTask<string?> PickMplsAsync(CancellationToken cancellationToken) => ValueTask.FromResult<string?>(null);

        public ValueTask<ChapterTextDocument?> PickChapterNameTemplateAsync(CancellationToken cancellationToken) => ValueTask.FromResult<ChapterTextDocument?>(null);

        public ValueTask<ChapterTextDocument?> PickLuaExpressionScriptAsync(CancellationToken cancellationToken) => ValueTask.FromResult<ChapterTextDocument?>(null);

        public ValueTask<ChapterSourceDocument?> ConvertDropAsync(object drop, CancellationToken cancellationToken)
        {
            DropConversionCount++;
            return ValueTask.FromResult<ChapterSourceDocument?>(new LocalPathChapterSource("drop.txt"));
        }
    }

    private sealed class FixedSettingsCloseConfirmation(SettingsCloseAction action) : ISettingsCloseConfirmationPort
    {
        public int Calls { get; private set; }

        public SettingsCloseRequest? LastRequest { get; private set; }

        public ValueTask<SettingsCloseResult> ConfirmCloseAsync(SettingsCloseRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            LastRequest = request;
            return ValueTask.FromResult(new SettingsCloseResult(action));
        }
    }
}
