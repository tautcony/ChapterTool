using Avalonia.Automation;
using Avalonia.Controls;

namespace ChapterTool.Avalonia.UI.Views;

/// <summary>Represents the user action selected in <see cref="ConfirmationDialog"/>.</summary>
public enum ConfirmationDialogChoice
{
    Cancel,
    Primary,
    Destructive,
}

/// <summary>Configures the content and actions for <see cref="ConfirmationDialog"/>.</summary>
public sealed record ConfirmationDialogOptions(
    string Title,
    string Message,
    string PrimaryText,
    string CancelText,
    string? DestructiveText = null,
    string? NoteText = null,
    string? PrimaryName = null,
    string? CancelName = null,
    string? DestructiveName = null);

/// <summary>Provides a unified XAML confirmation dialog matching the shared desktop design language.</summary>
public sealed partial class ConfirmationDialog : Window
{
    public ConfirmationDialog()
    {
        InitializeComponent();
    }

    public ConfirmationDialog(ConfirmationDialogOptions options)
        : this()
    {
        ArgumentNullException.ThrowIfNull(options);

        Title = options.Title;
        TitleText.Text = options.Title;
        MessageText.Text = options.Message;

        if (!string.IsNullOrWhiteSpace(options.NoteText))
        {
            NoteBorder.IsVisible = true;
            NoteText.Text = options.NoteText;
        }

        PrimaryButton.Content = options.PrimaryText;
        CancelButton.Content = options.CancelText;
        ApplyButtonId(PrimaryButton, options.PrimaryName);
        ApplyButtonId(CancelButton, options.CancelName);

        PrimaryButton.Click += (_, _) => Close(ConfirmationDialogChoice.Primary);
        CancelButton.Click += (_, _) => Close(ConfirmationDialogChoice.Cancel);

        if (!string.IsNullOrWhiteSpace(options.DestructiveText))
        {
            DestructiveButton.IsVisible = true;
            DestructiveButton.Content = options.DestructiveText;
            ApplyButtonId(DestructiveButton, options.DestructiveName);
            DestructiveButton.Click += (_, _) => Close(ConfirmationDialogChoice.Destructive);
        }
    }

    private static void ApplyButtonId(Button button, string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        AutomationProperties.SetAutomationId(button, id);
    }
}
