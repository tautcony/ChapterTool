using ChapterTool.Avalonia.UI.Logging;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Avalonia.UI.Workflows;
using ChapterTool.Core.Diagnostics;
using ChapterTool.Core.Importing;
using Microsoft.Extensions.Logging;

namespace ChapterTool.Avalonia.UI.ViewModels;

/// <content>Contains status and application-log behavior for the main window.</content>
public sealed partial class MainWindowViewModel
{
    internal void SetStatus(string? key, params (string Name, object? Value)[] arguments)
        => statusDiagnosticsPresenter.SetStatus(key, arguments);

    internal void SetStatus(string? key, ChapterDiagnostic? diagnostic, params (string Name, object? Value)[] arguments)
        => statusDiagnosticsPresenter.SetStatus(key, diagnostic, arguments);

    private void SetProgressStatus(ChapterImportProgressPhase? phase, params (string Name, object? Value)[] arguments)
        => statusDiagnosticsPresenter.SetProgress(phase, arguments);

    private void ClearProgressStatus() => statusDiagnosticsPresenter.ClearProgress();

    internal string LocalizeDiagnostic(ChapterDiagnostic diagnostic) => statusDiagnosticsPresenter.LocalizeDiagnostic(diagnostic);

    internal ILogger Logger => statusDiagnosticsPresenter.Logger;

    private void RefreshLocalizedState()
    {
        RefreshFrameRateReview();
        OnPropertyChanged(nameof(ChapterCountDisplay));
        OnPropertyChanged(nameof(SelectedRowCountDisplay));
        NotifyShortcutHintProperties();
        RefreshChapterNameModeOptions();
        RefreshFrameRateDisplayOptions();
        RefreshXmlLanguageDisplayOptions(notify: true);
        displayOptionCoordinator.RebuildClipDisplayOptions(ClipOptions, ClipDisplayOptions);
        OnPropertyChanged(nameof(ClipDisplayOptions));
        OnPropertyChanged(nameof(SelectedClipDisplayOption));

        if (string.IsNullOrEmpty(ChapterNameTemplateText))
        {
            ChapterNameTemplateStatus = Localizer.GetString("Status.TemplateNotSelected");
        }

        statusDiagnosticsPresenter.RefreshLocalizedStatus();
    }

    private void RefreshXmlLanguageDisplayOptions(bool notify)
    {
        displayOptionCoordinator.RefreshXmlLanguageDisplayOptions(xmlLanguageDisplayOptions);

        if (notify)
        {
            OnPropertyChanged(nameof(XmlLanguageDisplayOptions));
            OnPropertyChanged(nameof(SelectedXmlLanguageDisplayOption));
        }
    }

    private void RefreshChapterNameModeOptions()
    {
        isRefreshingChapterNameModeOptions = true;
        try
        {
            displayOptionCoordinator.RefreshChapterNameModeOptions(ChapterNameModeOptions);
        }
        finally
        {
            isRefreshingChapterNameModeOptions = false;
        }

        OnPropertyChanged(nameof(ChapterNameModeIndex));
    }

    private void RefreshFrameRateDisplayOptions()
    {
        displayOptionCoordinator.RefreshFrameRateDisplayOptions(FrameRateDisplayOptions);

        OnPropertyChanged(nameof(FrameRateDisplayOptions));
    }

    private void LogImportSummary(string operation, ChapterImportResult result) => statusDiagnosticsPresenter.LogImportSummary(operation, result);

    internal void LogDiagnostics(string operation, IReadOnlyList<ChapterDiagnostic> diagnostics)
        => statusDiagnosticsPresenter.LogDiagnostics(operation, diagnostics);

    private void LogImportDiagnostics(string operation, IReadOnlyList<ChapterDiagnostic> diagnostics)
        => statusDiagnosticsPresenter.LogDiagnostics(
            operation,
            [.. diagnostics.Where(static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning)]);

    public ValueTask ReportUnexpectedUiException(Exception exception)
    {
        if (exception is LocalizedHostEffectException hostEffectFailure)
        {
            SetStatus(hostEffectFailure.ResourceKey);
            Logger.HostEffectFailed(exception, Localizer.GetString(hostEffectFailure.ResourceKey));
            return ValueTask.CompletedTask;
        }

        SetStatus("Status.UnexpectedError");
        Logger.UnexpectedUiFailure(exception, exception.Message);
        return ValueTask.CompletedTask;
    }

    public void ReportSourceReadFailure(string operation, IReadOnlyList<ChapterDiagnostic> diagnostics)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(diagnostics);
        var failure = diagnostics.FirstOrDefault(static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Error);
        if (failure is null)
        {
            return;
        }

        SetStatus(null, failure);
        LogDiagnostics(operation, diagnostics);
    }

    internal static LogLevel LogLevelFor(DiagnosticSeverity severity) => StatusDiagnosticsPresenter.LogLevelFor(severity);
}
