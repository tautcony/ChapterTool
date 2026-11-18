using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ChapterTool.Wasm.Views;

internal sealed class BrowserStartupView : UserControl
{
    private readonly StackPanel content;
    private readonly Button retry;
    private readonly Func<Task> retryAction;
    private TextBlock? status;

    public BrowserStartupView(Func<Task> retryAction)
    {
        ArgumentNullException.ThrowIfNull(retryAction);
        this.retryAction = retryAction;

        retry = new Button
        {
            Content = "Retry",
            IsVisible = false
        };
        AutomationProperties.SetAutomationId(retry, "BrowserStartupRetry");
        retry.Click += async (_, _) => await this.retryAction();

        content = new StackPanel
        {
            Spacing = 12,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { retry }
        };
        Content = new Border
        {
            Padding = new Thickness(24),
            Child = content
        };
    }

    public void SetLoading()
    {
        if (status is not null)
        {
            content.Children.Remove(status);
            status = null;
        }

        retry.IsVisible = false;
    }

    public void SetStatus(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        if (status is not null)
        {
            status.Text = message;
            retry.IsVisible = false;
        }
    }

    public void SetFontFailure()
        => SetFailure("Required browser fonts could not be loaded. Check your connection and retry.");

    public void SetFailure(string message)
    {
        status ??= CreateStatus();
        if (!content.Children.Contains(status))
        {
            content.Children.Insert(0, status);
        }

        SetStatus(message);
        retry.IsVisible = true;
    }

    private static TextBlock CreateStatus()
    {
        var textBlock = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap
        };
        AutomationProperties.SetAutomationId(textBlock, "BrowserStartupStatus");
        return textBlock;
    }
}
