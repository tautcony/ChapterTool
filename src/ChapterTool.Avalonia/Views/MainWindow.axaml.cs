using Avalonia.Controls;
using ChapterTool.Avalonia.UI.ViewModels;
using ChapterTool.Avalonia.UI.Views;
using ChapterTool.Avalonia.UI.Views.Controls;

namespace ChapterTool.Avalonia.Views;

/// <summary>Provides the desktop lifetime wrapper for the shared main view.</summary>
public sealed partial class MainWindow : Window
{
    private ExpressionEditor? expressionEditor;

    public MainWindow()
    {
        InitializeComponent();
        Closing += OnClosing;
    }

    public MainWindow(MainView mainView, string title)
        : this()
    {
        Title = title;
        Width = 920;
        Height = 620;
        MinWidth = 760;
        MinHeight = 520;
        Content = mainView;
        DataContext = mainView.DataContext;
        expressionEditor = mainView.FindControl<ExpressionEditor>("ExpressionBox");
        if (expressionEditor is not null)
        {
            expressionEditor.MultilineExpansionChanged += OnExpressionEditorMultilineExpansionChanged;
        }
        Closed += OnClosed;
    }

    private void OnExpressionEditorMultilineExpansionChanged(
        object? sender,
        ExpressionEditorExpansionChangedEventArgs args)
    {
        var nextHeight = Math.Max(MinHeight, Height + args.HeightDelta);
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is not null)
        {
            var scaling = RenderScaling <= 0 ? 1 : RenderScaling;
            var workingHeight = screen.WorkingArea.Height / scaling;
            nextHeight = Math.Min(nextHeight, workingHeight);
        }

        Height = nextHeight;
    }

    private void OnClosed(object? sender, EventArgs args)
    {
        if (expressionEditor is not null)
        {
            expressionEditor.MultilineExpansionChanged -= OnExpressionEditorMultilineExpansionChanged;
            expressionEditor = null;
        }

        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.EndDocumentSession();
        }
    }
}
