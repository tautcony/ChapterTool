using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using ChapterTool.Avalonia.UI.Localization;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Avalonia.UI.ViewModels;
using ChapterTool.Avalonia.UI.Views.Controls;
using ChapterTool.Core.Exporting;
using ChapterTool.Core.Models;

namespace ChapterTool.Avalonia.Headless.Tests.Headless;

[Collection(AvaloniaHeadlessTestCollection.Name)]
public sealed class MainWindowInteractionHeadlessTests
{
    [AvaloniaFact]
    public async Task First_load_preserves_expression_typed_in_empty_window()
    {
        using var host = new MainWindowHeadlessTestHost();
        await host.LayoutAsync();
        var editor = host.RequiredControl<ExpressionEditor>("ExpressionBox");
        editor.MoveCaretToEnd();
        host.Window.KeyTextInput(" + 1");
        await host.LayoutAsync();
        Assert.Equal("t + 1", host.ViewModel.Expression);

        await host.LoadAsync("movie.txt");

        Assert.NotEmpty(host.ViewModel.Rows);
        Assert.Equal("t + 1", editor.EditorText);
        Assert.Equal("t + 1", host.ViewModel.Expression);
        host.ViewModel.RefreshExpressionPreviewNow();
        Assert.True(host.ViewModel.CanApplyContentPreview);
        Assert.Single(host.ViewModel.HistoryEntries);
    }

    [AvaloniaFact]
    public async Task Template_picker_cancellation_preserves_draft_and_document_selection_loads_content()
    {
        using var host = new MainWindowHeadlessTestHost();
        await host.LoadAsync("movie.txt");
        host.ViewModel.ChapterNameTemplateText = "Keep this draft";
        host.ViewModel.ChapterNameTemplateStatus = "keep.txt";
        host.ViewModel.ChapterNameModeIndex = 2;

        host.FilePickerService.ChapterNameTemplate = null;
        await host.MainView.LoadChapterNameTemplateCommand.ExecuteAsync();

        Assert.Equal("Keep this draft", host.ViewModel.ChapterNameTemplateText);
        Assert.Equal("keep.txt", host.ViewModel.ChapterNameTemplateStatus);

        host.FilePickerService.ChapterNameTemplate = new ChapterTextDocument("names.txt", "Opening"u8.ToArray());
        await host.MainView.LoadChapterNameTemplateCommand.ExecuteAsync();

        Assert.Equal("Opening", host.ViewModel.ChapterNameTemplateText);
        Assert.True(host.ViewModel.IsContentPreviewPending);
    }

    [AvaloniaFact]
    public async Task Lua_picker_loads_selected_content_and_rejects_invalid_encoding()
    {
        using var host = new MainWindowHeadlessTestHost();
        await host.LoadAsync("movie.txt");
        host.ViewModel.Expression = "t + 1";
        host.ViewModel.ExpressionSourceName = "previous.lua";
        host.FilePickerService.LuaExpressionScript = null;

        await host.MainView.LoadLuaExpressionScriptCommand.ExecuteAsync();

        Assert.Equal("t + 1", host.ViewModel.Expression);
        Assert.Equal("previous.lua", host.ViewModel.ExpressionSourceName);

        host.FilePickerService.LuaExpressionScript = new ChapterTextDocument("script.lua", "t + 2"u8.ToArray());

        await host.MainView.LoadLuaExpressionScriptCommand.ExecuteAsync();

        Assert.Equal("t + 2", host.ViewModel.Expression);
        Assert.Equal("script.lua", host.ViewModel.ExpressionSourceName);

        host.FilePickerService.LuaExpressionScript = new ChapterTextDocument("invalid.lua", [0xC3, 0x28]);
        await host.MainView.LoadLuaExpressionScriptCommand.ExecuteAsync();

        Assert.Equal("t + 2", host.ViewModel.Expression);
        Assert.Equal("script.lua", host.ViewModel.ExpressionSourceName);
        Assert.Contains("could not be decoded", host.ViewModel.StatusText, StringComparison.Ordinal);

        var editor = host.RequiredControl<ExpressionEditor>("ExpressionBox");
        editor.Text = "t +";
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);

        Assert.True(editor.HasDiagnostic);
        var positioned = Assert.Single(editor.AuthoringService!.Analyze(editor.Text, editor.Text.Length).Diagnostics);
        Assert.Equal(2, positioned.Start);
        Assert.Equal(1, positioned.Length);
    }

    [AvaloniaTheory]
    [InlineData("zh-CN")]
    [InlineData("en-US")]
    [InlineData("ja-JP")]
    public async Task Bound_options_and_stable_column_tags_work_across_ui_languages(string culture)
    {
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.txt",
            MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Ogm, "movie.txt", "Intro")));
        host.Localizer.SetCulture(culture);
        await host.LoadAsync("movie.txt");

        // Bound options are authoritative for save/preview paths.
        host.ViewModel.SaveFormatIndex = ChapterExportFormats.IndexOf(ChapterExportFormat.Txt);
        host.ViewModel.OrderShift = 1;
        host.ViewModel.SourcePath = "movie.txt";

        var formatBox = host.RequiredControl<ComboBox>("FormatBox");
        var orderShift = host.RequiredControl<NumericUpDown>("OrderShiftBox");
        Assert.Equal(host.ViewModel.SaveFormatIndex, formatBox.SelectedIndex);
        Assert.Equal(1, (int)(orderShift.Value ?? -1));

        await host.ViewModel.SaveCommand.ExecuteAsync();
        Assert.Equal(1, host.SaveService.Calls);
        host.ViewModel.OrderShift = 0;

        var grid = host.RequiredControl<DataGrid>("ChapterGrid");
        var tags = grid.Columns
            .Select(column => column.Tag as string ?? column.Tag?.ToString() ?? string.Empty)
            .Where(static tag => tag.Length > 0)
            .ToArray();
        Assert.Equal(
            new[] { ChapterGridColumnIds.Time, ChapterGridColumnIds.Name, ChapterGridColumnIds.Frames },
            tags);

        // Language-independent routing: stable Tag identity, not header text.
        await host.ViewModel.EditNameCommand.ExecuteAsync(new ChapterCellEdit(0, $"Renamed-{culture}"));
        Assert.Equal($"Renamed-{culture}", host.ViewModel.Rows[0].Name);
    }

    [AvaloniaFact]
    public async Task Grid_cell_edit_commit_updates_the_row()
    {
        using var host = new MainWindowHeadlessTestHost();
        await host.LayoutAsync();
        await host.LoadAsync("movie.txt");
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);

        var grid = host.RequiredControl<DataGrid>("ChapterGrid");
        grid.Focus();
        host.Window.KeyPress(Key.Home, RawInputModifiers.None, PhysicalKey.Home, string.Empty);
        host.Window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, string.Empty);
        host.Window.KeyPress(Key.F2, RawInputModifiers.None, PhysicalKey.F2, string.Empty);
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);

        var editor = grid.GetVisualDescendants()
            .OfType<TextBox>()
            .Single(textBox => textBox.Classes.Contains("gridEditor"));

        editor.Text = "00:00:10.000";
        host.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, string.Empty);
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);

        Assert.Contains(host.ViewModel.Rows, row => row.TimeText.StartsWith("00:00:10", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task Meta_undo_and_redo_use_the_focused_grid_text_box_stack()
    {
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.txt",
            MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Ogm, "movie.txt", "Opening")));
        await host.LayoutAsync();
        await host.LoadAsync("movie.txt");

        var grid = host.RequiredControl<DataGrid>("ChapterGrid");
        var nameColumn = Assert.Single(grid.Columns, column =>
            string.Equals(column.Tag?.ToString(), ChapterGridColumnIds.Name, StringComparison.Ordinal));
        var row = host.ViewModel.Rows[0];
        var historyHead = Assert.Single(host.ViewModel.HistoryEntries, entry => entry.IsCurrent).Id;
        grid.SelectedItem = row;
        grid.CurrentColumn = nameColumn;
        grid.Focus();
        host.Window.KeyPress(Key.F2, RawInputModifiers.None, PhysicalKey.F2, string.Empty);
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);

        var editor = grid.GetVisualDescendants()
            .OfType<TextBox>()
            .Single(textBox => textBox.Classes.Contains("gridEditor"));
        editor.Focus();
        editor.SelectAll();
        host.Window.KeyTextInput("Edited opening");
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);
        Assert.Equal("Edited opening", editor.Text);

        host.Window.KeyPress(Key.Z, RawInputModifiers.Meta, PhysicalKey.Z, "z");
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);
        Assert.Equal("Opening", editor.Text);
        Assert.Equal(historyHead, Assert.Single(host.ViewModel.HistoryEntries, entry => entry.IsCurrent).Id);

        host.Window.KeyPress(Key.Z, RawInputModifiers.Meta | RawInputModifiers.Shift, PhysicalKey.Z, "Z");
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);
        Assert.Equal("Edited opening", editor.Text);
        Assert.Equal(historyHead, Assert.Single(host.ViewModel.HistoryEntries, entry => entry.IsCurrent).Id);

        host.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, string.Empty);
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);
        Assert.Equal("Edited opening", row.Name);
        Assert.NotEqual(historyHead, Assert.Single(host.ViewModel.HistoryEntries, entry => entry.IsCurrent).Id);
    }

    [AvaloniaFact]
    public async Task Last_chapter_cell_can_be_scrolled_to_and_committed()
    {
        var names = Enumerable.Range(1, 80).Select(index => $"Chapter {index:D2}").ToArray();
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.txt",
            MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Ogm, "movie.txt", names)));
        await host.LoadAsync("movie.txt");
        await host.LayoutAsync(width: 760, height: 520);

        var grid = host.RequiredControl<DataGrid>("ChapterGrid");
        var nameColumn = Assert.Single(grid.Columns, column =>
            string.Equals(column.Tag?.ToString(), ChapterGridColumnIds.Name, StringComparison.Ordinal));
        var lastRow = host.ViewModel.Rows[^1];
        grid.SelectedItem = lastRow;
        grid.CurrentColumn = nameColumn;
        grid.ScrollIntoView(lastRow, nameColumn);
        Assert.Same(lastRow, grid.SelectedItem);
        grid.Focus();
        host.Window.KeyPress(Key.F2, RawInputModifiers.None, PhysicalKey.F2, string.Empty);
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);

        var editor = grid.GetVisualDescendants()
            .OfType<TextBox>()
            .Single(textBox => textBox.Classes.Contains("gridEditor"));
        editor.Text = "Last row committed";
        host.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, string.Empty);
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);

        Assert.Equal("Last row committed", lastRow.Name);
    }

    [AvaloniaFact]
    public async Task Chapter_grid_empty_image_is_visible_until_rows_load()
    {
        using var host = new MainWindowHeadlessTestHost();
        await host.LayoutAsync();

        var emptyImage = host.RequiredControl<Control>("ChapterGridEmptyImage");
        var grid = host.RequiredControl<DataGrid>("ChapterGrid");

        Assert.True(host.ViewModel.IsChapterGridEmpty);
        Assert.True(emptyImage.IsVisible);
        Assert.True(grid.IsVisible);

        await host.LoadAsync("movie.txt");

        Assert.False(host.ViewModel.IsChapterGridEmpty);
        Assert.False(emptyImage.IsVisible);
        Assert.NotEmpty(host.ViewModel.Rows);
    }

    [AvaloniaFact]
    public async Task Row_context_commands_are_exposed_from_visible_grid_surface()
    {
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.txt",
            MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Ogm, "movie.txt", "Intro", "Ending")));
        await host.LoadAsync("movie.txt");

        host.SelectRows(1);
        var grid = host.RequiredControl<DataGrid>("ChapterGrid");

        Assert.Same(host.ViewModel.Rows[1], Assert.Single(grid.SelectedItems.Cast<object>()));
        Assert.True(MainWindowHeadlessTestHost.RequiredMenuItem(grid, "InsertMenuItem").IsEnabled);
        Assert.True(MainWindowHeadlessTestHost.RequiredMenuItem(grid, "DeleteMenuItem").IsEnabled);
        Assert.NotNull(MainWindowHeadlessTestHost.RequiredMenuItem(grid, "ZonesMenuItem").Command);
        Assert.NotNull(MainWindowHeadlessTestHost.RequiredMenuItem(grid, "ForwardShiftMenuItem").Command);
    }

    [AvaloniaTheory]
    [InlineData("en-US", "Expression editor")]
    [InlineData("zh-CN", "表达式")]
    [InlineData("ja-JP", "式エディター")]
    public async Task Expression_tool_is_reachable_from_the_localized_grid_context_menu(string culture, string title)
    {
        using var host = new MainWindowHeadlessTestHost(
            MainWindowHeadlessTestHost.ImportResult(
                "movie.txt",
                MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Ogm, "movie.txt", "Intro")),
            localizer: new AppLocalizationManager(culture));
        await host.LoadAsync("movie.txt");

        var menuItem = MainWindowHeadlessTestHost.RequiredMenuItem(
            host.RequiredControl<DataGrid>("ChapterGrid"),
            "ExpressionToolMenuItem");

        Assert.Equal(title, Assert.IsType<string>(menuItem.Header));
        Assert.True(menuItem.IsEnabled);
        Assert.Same(host.ViewModel.ExpressionCommand, menuItem.Command);

        await host.ViewModel.ExpressionCommand.ExecuteAsync();

        Assert.Equal("expression", Assert.Single(host.WindowService.Opened));
        Assert.Single(host.WindowService.Requests);
    }

    [AvaloniaFact]
    public async Task Keyboard_shortcuts_route_through_rendered_window()
    {
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.mpls",
            MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Mpls, "00001", "A"),
            MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Mpls, "00002", "B")));
        host.FilePickerService.SourcePath = "movie.mpls";
        await host.LayoutAsync();
        await host.FocusAndPressAsync(Key.O, KeyModifiers.Control);
        await host.FocusAndPressAsync(Key.S, KeyModifiers.Control);
        await host.FocusAndPressAsync(Key.S, KeyModifiers.Alt);
        await host.FocusAndPressAsync(Key.R, KeyModifiers.Control);
        await host.FocusAndPressAsync(Key.F5);
        await host.FocusAndPressAsync(Key.L, KeyModifiers.Control);
        await host.FocusAndPressAsync(Key.F11);

        var normalizedPath = Path.GetFullPath("movie.mpls");
        Assert.Equal([normalizedPath, normalizedPath, normalizedPath], host.LoadService.Paths);
        Assert.Equal(1, host.SaveService.Calls);
        Assert.Contains("log", host.WindowService.Opened);
        Assert.Contains("preview", host.WindowService.Opened);
    }

    [AvaloniaFact]
    public async Task History_tool_entry_preserves_branches_and_shortcuts_respect_editor_focus()
    {
        using var host = new MainWindowHeadlessTestHost();
        await host.LoadAsync("movie.txt");
        Assert.True(host.ViewModel.HasHistory);
        Assert.True(host.ViewModel.CanOpenHistory);
        await host.ViewModel.HistoryCommand.ExecuteAsync();
        Assert.Contains("history", host.WindowService.Opened);
        await host.ViewModel.EditNameCommand.ExecuteAsync(new ChapterCellEdit(0, "First"));
        var firstNode = Assert.Single(host.ViewModel.HistoryEntries, entry => entry.IsCurrent);
        await host.ViewModel.UndoCommand.ExecuteAsync();
        await host.ViewModel.EditNameCommand.ExecuteAsync(new ChapterCellEdit(0, "Alternate"));
        var alternateNode = Assert.Single(host.ViewModel.HistoryEntries, entry => entry.IsCurrent);
        Assert.NotEqual(firstNode.Id, alternateNode.Id);

        await host.ViewModel.NavigateHistoryCommand.ExecuteAsync(firstNode.Id);
        Assert.Equal("First", host.ViewModel.Rows[0].Name);
        Assert.Contains(host.ViewModel.HistoryEntries, entry => entry.IsCurrent && entry.Id == firstNode.Id);

        await host.FocusAndPressAsync(Key.Z, KeyModifiers.Control);
        Assert.Equal("Intro", host.ViewModel.Rows[0].Name);
        var cursor = Assert.Single(host.ViewModel.HistoryEntries, entry => entry.IsCurrent).Id;

        var expressionBox = host.RequiredControl<ExpressionEditor>("ExpressionBox");
        expressionBox.Focus();
        host.Window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "z");
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);
        Assert.Equal(cursor, Assert.Single(host.ViewModel.HistoryEntries, entry => entry.IsCurrent).Id);

    }

    [AvaloniaTheory]
    [InlineData(Key.Delete, PhysicalKey.Delete, "tme")]
    [InlineData(Key.Back, PhysicalKey.Backspace, "ime")]
    public async Task Editing_keys_in_expression_editor_change_text_without_deleting_selected_chapter_rows(
        Key key,
        PhysicalKey physicalKey,
        string expectedText)
    {
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.txt",
            MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Ogm, "movie.txt", "Intro", "Ending")));
        await host.LoadAsync("movie.txt");
        host.SelectRows(1);

        var expressionBox = host.RequiredControl<ExpressionEditor>("ExpressionBox");
        expressionBox.Text = "time";
        expressionBox.SetCaretOffsetForTesting(1);
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);

        host.Window.KeyPress(key, RawInputModifiers.None, physicalKey, string.Empty);
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);

        Assert.Equal(expectedText, expressionBox.EditorText);
        Assert.Equal(2, host.ViewModel.Rows.Count);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Expression_tab_focus_supports_backspace_and_text_input(bool selectAll)
    {
        using var host = new MainWindowHeadlessTestHost();
        await host.LayoutAsync();
        var expressionBox = host.RequiredControl<ExpressionEditor>("ExpressionBox");
        expressionBox.Text = "t/3.33";
        host.RequiredControl<DataGrid>("ChapterGrid").Focus();
        for (var i = 0; i < 40 && !expressionBox.IsKeyboardFocusWithin; i++)
        {
            host.Window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, string.Empty);
            await host.LayoutAsync();
        }
        var inner = expressionBox.GetVisualDescendants().OfType<AvaloniaEdit.TextEditor>().Single();
        Assert.Same(inner.TextArea, host.Window.FocusManager!.GetFocusedElement());
        inner.CaretOffset = inner.Document.TextLength;
        if (selectAll)
        {
            inner.SelectAll();
        }
        host.Window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, string.Empty);
        await host.LayoutAsync();
        var expectedAfterDeletion = selectAll ? string.Empty : "t/3.3";
        Assert.Equal(expectedAfterDeletion, expressionBox.EditorText);

        host.Window.KeyTextInput("2");
        await host.LayoutAsync();
        Assert.Equal(expectedAfterDeletion + "2", expressionBox.EditorText);
        host.Window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, string.Empty);
        await host.LayoutAsync();
        Assert.Equal(expectedAfterDeletion, expressionBox.EditorText);

        host.RequiredControl<DataGrid>("ChapterGrid").Focus();
        inner.TextArea.Focus();
        host.Window.KeyTextInput("4");
        await host.LayoutAsync();
        Assert.Equal(expectedAfterDeletion + "4", expressionBox.EditorText);
        host.Window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, string.Empty);
        await host.LayoutAsync();
        Assert.Equal(expectedAfterDeletion, expressionBox.EditorText);
    }

    [AvaloniaFact]
    public async Task Shifted_plus_character_is_inserted_in_expression_editor()
    {
        using var host = new MainWindowHeadlessTestHost();
        await host.LayoutAsync();
        var expressionBox = host.RequiredControl<ExpressionEditor>("ExpressionBox");
        expressionBox.Text = "t ";
        expressionBox.MoveCaretToEnd();
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);

        host.Window.KeyPress(Key.OemPlus, RawInputModifiers.Shift, PhysicalKey.Equal, "+");
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);

        Assert.Equal("t +", expressionBox.EditorText);
    }

    [AvaloniaFact]
    public async Task Expanding_expression_editor_grows_window_downward_without_moving_its_top()
    {
        using var host = new MainWindowHeadlessTestHost();
        await host.LayoutAsync();
        var expressionBox = host.RequiredControl<ExpressionEditor>("ExpressionBox");
        expressionBox.Text = "local offset = 1\nreturn t + offset";
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);
        var chapterGrid = host.RequiredControl<DataGrid>("ChapterGrid");
        var initialHeight = host.Window.Height;
        var initialPosition = host.Window.Position;
        var initialGridHeight = chapterGrid.Bounds.Height;

        expressionBox.IsMultilineExpanded = true;
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);

        Assert.InRange(host.Window.Height - initialHeight, 98, 112);
        Assert.Equal(initialPosition, host.Window.Position);
        Assert.Equal(132, expressionBox.ActualEditorHeightForTesting);
        Assert.True(chapterGrid.Bounds.Height >= initialGridHeight - 1);

        expressionBox.IsMultilineExpanded = false;
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);

        Assert.InRange(Math.Abs(host.Window.Height - initialHeight), 0, 1);
        Assert.Equal(initialPosition, host.Window.Position);
        Assert.Equal(32, expressionBox.ActualEditorHeightForTesting);
        Assert.InRange(Math.Abs(chapterGrid.Bounds.Height - initialGridHeight), 0, 1);
    }

    [AvaloniaFact]
    public async Task Expression_edit_requires_preview_and_apply_and_rejects_invalid_candidate()
    {
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.txt",
            MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Ogm, "movie.txt", "Intro")));
        await host.LoadAsync("movie.txt");
        host.ViewModel.Expression = "t + 1";
        Assert.Equal("00:00:00.000", Assert.Single(host.ViewModel.Rows).TimeText);
        var originalFrames = Assert.Single(host.ViewModel.Rows).FramesInfo;
        host.ViewModel.RefreshExpressionPreviewNow();
        Assert.True(host.ViewModel.CanApplyContentPreview);
        Assert.Equal("00:00:00.000", Assert.Single(host.ViewModel.Rows).TimeText);
        Assert.Equal("00:00:01.000", host.ViewModel.Rows[0].PreviewTimeText);
        Assert.Empty(host.ViewModel.ExpressionPreviewText);
        await host.ViewModel.ApplyContentPreviewCommand.ExecuteAsync();
        Assert.Equal("00:00:01.000", Assert.Single(host.ViewModel.Rows).TimeText);
        Assert.Equal("24", Assert.Single(host.ViewModel.Rows).FramesInfo);
        await host.ViewModel.UndoCommand.ExecuteAsync();
        Assert.Equal("00:00:00.000", Assert.Single(host.ViewModel.Rows).TimeText);
        Assert.Equal(originalFrames, Assert.Single(host.ViewModel.Rows).FramesInfo);
        await host.ViewModel.RedoCommand.ExecuteAsync();
        Assert.Equal("00:00:01.000", Assert.Single(host.ViewModel.Rows).TimeText);
        Assert.Equal("24", Assert.Single(host.ViewModel.Rows).FramesInfo);

        host.ViewModel.Expression = "t +";
        host.ViewModel.RefreshExpressionPreviewNow();
        Assert.False(host.ViewModel.CanApplyContentPreview);
        Assert.Equal("00:00:01.000", Assert.Single(host.ViewModel.Rows).TimeText);
        await host.ViewModel.CancelContentPreviewCommand.ExecuteAsync();

        host.ViewModel.Expression = "t + 2";
        Assert.Equal("00:00:01.000", Assert.Single(host.ViewModel.Rows).TimeText);
        host.ViewModel.RefreshExpressionPreviewNow();
        Assert.True(host.ViewModel.CanApplyContentPreview);
        await host.ViewModel.ApplyContentPreviewCommand.ExecuteAsync();
        Assert.Equal("00:00:03.000", Assert.Single(host.ViewModel.Rows).TimeText);

        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);
        Assert.Equal("00:00:03.000", Assert.Single(host.ViewModel.Rows).TimeText);
    }

    [AvaloniaFact]
    public async Task Preview_discard_and_apply_keep_the_selected_last_row_and_scroll_position()
    {
        var chapterNames = Enumerable.Range(1, 80).Select(index => $"Repeated name {index % 2}").ToArray();
        using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
            "movie.txt",
            MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Ogm, "movie.txt", chapterNames)));
        await host.LoadAsync("movie.txt");
        await host.LayoutAsync(width: 760, height: 520);

        var grid = host.RequiredControl<DataGrid>("ChapterGrid");
        var lastRow = host.ViewModel.Rows[^1];
        var nameColumn = Assert.Single(grid.Columns, column =>
            string.Equals(column.Tag?.ToString(), ChapterGridColumnIds.Name, StringComparison.Ordinal));
        grid.SelectedItem = lastRow;
        grid.CurrentColumn = nameColumn;
        grid.ScrollIntoView(lastRow, nameColumn);
        grid.ApplyTemplate();
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);
        var scrollViewer = host.Window.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
        Assert.NotNull(scrollViewer);
        var offset = scrollViewer.Offset;

        host.ViewModel.Expression = "t + 1";
        host.ViewModel.RefreshExpressionPreviewNow();
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);
        Assert.Same(lastRow, grid.SelectedItem);
        Assert.Equal(offset, scrollViewer.Offset);
        Assert.Equal("Repeated name 0", lastRow.Name);
        Assert.True(lastRow.HasPreviewTimeChange);

        await host.ViewModel.CancelContentPreviewCommand.ExecuteAsync();
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);
        Assert.Same(lastRow, grid.SelectedItem);
        Assert.Equal(offset, scrollViewer.Offset);
        Assert.False(lastRow.HasPreviewTimeChange);

        host.ViewModel.RefreshExpressionPreviewNow();
        await host.MainView.ApplyContentPreviewCommand.ExecuteAsync();
        await MainWindowHeadlessTestHost.ExecuteLayoutAsync(host.Window);
        Assert.Same(host.ViewModel.Rows[^1], grid.SelectedItem);
        Assert.Equal(lastRow.ChapterId, Assert.IsType<ChapterRowViewModel>(grid.SelectedItem).ChapterId);
        Assert.Equal(offset, scrollViewer.Offset);
        Assert.Equal("00:13:11.000", host.ViewModel.Rows[^1].TimeText);
    }

    [AvaloniaFact]
    public async Task Context_menu_items_respect_capability_flags()
    {
        var root = Path.Combine(Path.GetTempPath(), "ChapterTool.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var mediaPath = Path.Combine(root, "clip.m2ts");
        await File.WriteAllBytesAsync(mediaPath, [0]);
        try
        {
            using var host = new MainWindowHeadlessTestHost(MainWindowHeadlessTestHost.ImportResult(
                Path.Combine(root, "movie.mpls"),
                MainWindowHeadlessTestHost.OptionWithMedia(
                    ChapterImportFormat.Mpls,
                    "00001",
                    new ReferencedMediaFile("clip.m2ts", "clip.m2ts"),
                    "A"),
                MainWindowHeadlessTestHost.Entry(ChapterImportFormat.Mpls, "00002", "B")));
            await host.LoadAsync(Path.Combine(root, "movie.mpls"));

            var loadButton = host.RequiredControl<SplitButton>("LoadButton");
            var grid = host.RequiredControl<DataGrid>("ChapterGrid");

            Assert.True(MainWindowHeadlessTestHost.RequiredFlyoutMenuItem(loadButton, "AppendLoadMenuItem").IsEnabled);
            Assert.True(MainWindowHeadlessTestHost.RequiredMenuItem(grid, "GridCombineMenuItem").IsEnabled);
            Assert.True(MainWindowHeadlessTestHost.RequiredMenuItem(grid, "OpenMediaMenuItem").IsEnabled);
            Assert.True(MainWindowHeadlessTestHost.RequiredMenuItem(grid, "InsertMenuItem").IsEnabled);
            Assert.True(MainWindowHeadlessTestHost.RequiredMenuItem(grid, "DeleteMenuItem").IsEnabled);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }

        using var emptyHost = new MainWindowHeadlessTestHost();
        await emptyHost.LayoutAsync();
        var emptyLoadButton = emptyHost.RequiredControl<SplitButton>("LoadButton");
        var emptyGrid = emptyHost.RequiredControl<DataGrid>("ChapterGrid");

        Assert.False(MainWindowHeadlessTestHost.RequiredFlyoutMenuItem(emptyLoadButton, "AppendLoadMenuItem").IsEnabled);
        Assert.False(MainWindowHeadlessTestHost.RequiredMenuItem(emptyGrid, "InsertMenuItem").IsEnabled);
        Assert.False(MainWindowHeadlessTestHost.RequiredMenuItem(emptyGrid, "DeleteMenuItem").IsEnabled);
    }
}
