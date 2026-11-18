using ChapterTool.Avalonia.UI.Localization;
using ChapterTool.Avalonia.UI.ViewModels;
using ChapterTool.Contracts.Configuration;
using ChapterTool.Core.Diagnostics;
using ChapterTool.Core.Editing;
using ChapterTool.Core.Exporting;
using ChapterTool.Core.Models;
using ChapterTool.Core.Session;
using ChapterTool.Core.Transform.Expressions;
using Microsoft.Extensions.Logging;
using DeleteRowsTimingMode = ChapterTool.Contracts.Configuration.DeleteRowsTimingMode;

namespace ChapterTool.Avalonia.UI.PlatformPorts.SessionPorts;

/// <summary>Owns the narrow session ports consumed by secondary tools.</summary>
public sealed class MainWindowPortAdapters
{
    public MainWindowPortAdapters(MainWindowViewModel owner)
    {
        Notifications = new MainShellNotificationPort(owner);
        Expression = new ExpressionSessionPortAdapter(owner, Notifications);
        Preferences = new PreferenceSinkAdapter(owner);
        ExportPreferences = new ExportPreferencePortAdapter(owner);
        NamingPreferences = new NamingPreferencePortAdapter(owner);
        ChapterEdit = new ChapterEditPortAdapter(owner);
        ContentOperations = new ChapterContentOperationPortAdapter(owner);
    }

    public ExpressionSessionPortAdapter Expression { get; }

    public IMainShellNotificationPort Notifications { get; }

    public PreferenceSinkAdapter Preferences { get; }

    public ExportPreferencePortAdapter ExportPreferences { get; }

    public NamingPreferencePortAdapter NamingPreferences { get; }

    public ChapterEditPortAdapter ChapterEdit { get; }

    public ChapterContentOperationPortAdapter ContentOperations { get; }
}

public sealed class ExpressionSessionPortAdapter(MainWindowViewModel owner, IMainShellNotificationPort? notifications = null) : IExpressionSessionPort
{
    private readonly IMainShellNotificationPort notifications = notifications ?? new MainShellNotificationPort(owner);

    public IAppLocalizer Localizer => owner.Localizer;

    public IReadOnlyList<ChapterExpressionPreset> ExpressionPresets => owner.ExpressionEngine.Presets;

    public string Expression => owner.Workspace.OperationDrafts.Expression;

    public string ExpressionPresetId => owner.Workspace.OperationDrafts.ExpressionPresetId;

    public string ExpressionSourceName => owner.Workspace.OperationDrafts.ExpressionSourceName;

    public FrameRateValue ComputationFrameRate => owner.ComputationFrameRate;

    public ValueTask<ChapterDiagnostic?> LoadScriptAsync(ChapterTextDocument document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        cancellationToken.ThrowIfCancellationRequested();
        string text;
        try
        {
            text = ChapterTextDocumentReader.Decode(document);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            var decodeDiagnostic = new ChapterDiagnostic(
                DiagnosticSeverity.Error,
                ChapterDiagnosticCode.InputReadFailed,
                "The selected Lua script could not be decoded.",
                Details: exception.Message);
            owner.LogDiagnostics("Lua expression script", [decodeDiagnostic]);
            owner.SetStatus("Status.LuaExpressionScriptLoadFailed", decodeDiagnostic, ("path", document.FileName));
            notifications.RefreshStatus();
            return ValueTask.FromResult<ChapterDiagnostic?>(decodeDiagnostic);
        }

        var script = string.IsNullOrWhiteSpace(text) ? "t" : text;
        var diagnostic = ValidateLuaExpressionScript(script, logDiagnostics: true);
        if (diagnostic is not null)
        {
            owner.SetStatus("Status.LuaExpressionScriptLoadFailed", diagnostic, ("path", document.FileName));
            notifications.RefreshStatus();
            return ValueTask.FromResult<ChapterDiagnostic?>(diagnostic);
        }

        owner.Expression = script;
        owner.ExpressionPresetId = string.Empty;
        owner.ExpressionSourceName = document.FileName;
        notifications.RefreshExpressionFields();
        owner.SetStatus("Status.LuaExpressionScriptLoaded", ("path", ExpressionSourceName));
        owner.Log(LogLevel.Information, $"Lua expression script loaded: path='{ExpressionSourceName}'", "Edit",
            ("path", ExpressionSourceName));
        return ValueTask.FromResult<ChapterDiagnostic?>(null);
    }

    public void SaveAppliedExpressionPreview(
        string expression,
        string expressionPresetId,
        string expressionSourceName,
        ExpressionPreviewProjection projection)
    {
        ArgumentNullException.ThrowIfNull(projection);
        owner.Workspace.SetExpressionOperationDrafts(expression, applyExpression: false, expressionPresetId, expressionSourceName);
        notifications.RefreshExpressionFields();
        owner.SetStatus("Expression.Preview.Applied",
            ("affected", projection.AffectedChapterCount),
            ("times", projection.TimeChangedChapterCount),
            ("frames", projection.FrameInformationChangedChapterCount));
        notifications.RefreshStatus();
    }

    public ChapterDiagnostic? ValidateLuaExpressionScript(string scriptText, bool logDiagnostics)
    {
        var result = new Core.Transform.ChapterExpressionService(owner.ExpressionEngine).Apply(
            ChapterExpressionValidation.CreateInput(owner.CurrentChapterSet), true,
            string.IsNullOrWhiteSpace(scriptText) ? "t" : scriptText,
            owner.ComputationFrameRate.IsKnown ? owner.ComputationFrameRate : null);
        if (logDiagnostics)
        {
            owner.LogDiagnostics("Lua expression script", result.Diagnostics);
        }

        return result.Diagnostics.FirstOrDefault();
    }

    public string FormatDiagnosticForDisplay(ChapterDiagnostic diagnostic) => owner.LocalizeDiagnostic(diagnostic);
}

public sealed class PreferenceSinkAdapter(MainWindowViewModel owner) : IPreferenceSink
{
    public IAppLocalizer Localizer => owner.Localizer;

    public string UiLanguage => owner.UiLanguage;

    public int SaveFormatIndex => owner.SaveFormatIndex;

    public string XmlLanguage => owner.XmlLanguage;

    public OutputTextEncoding OutputTextEncoding => owner.OutputTextEncoding;

    public decimal FrameAccuracyTolerance => owner.FrameAccuracyTolerance;

    public bool ShowRepeatingFrameDecimals => owner.ShowRepeatingFrameDecimals;

    public ChapterEditingOptions EditingOptions => owner.EditingOptions;

    public void ApplyLoadedSettings(AppSettings settings) => ApplyPreferences(settings, applyDefaultSaveFormat: true);

    public void ApplyLivePreferences(AppSettings settings) => ApplyPreferences(settings, applyDefaultSaveFormat: false);

    public async ValueTask SaveUiLanguageAsync(string language, CancellationToken cancellationToken)
    {
        owner.UiLanguage = AppLanguage.Normalize(language);
        Localizer.SetCulture(owner.UiLanguage);
        if (owner.SettingsStore is null)
        {
            return;
        }

        await owner.SettingsStore.UpdateAsync(
            current => current with { Application = current.Application with { Language = owner.UiLanguage } },
            cancellationToken);
        owner.Log(LogLevel.Information, $"Language set to {owner.UiLanguage}", "Settings",
            ("language", owner.UiLanguage));
        owner.NotifyStateChanged();
    }

    private void ApplyPreferences(AppSettings settings, bool applyDefaultSaveFormat)
    {
        owner.SaveDirectory = ChapterSavePath.CleanOptionalPath(settings.SavingPath);
        owner.UiLanguage = AppLanguage.Normalize(settings.Language);
        Localizer.SetCulture(owner.UiLanguage);
        if (applyDefaultSaveFormat
            && Enum.TryParse<ChapterExportFormat>(settings.DefaultSaveFormat, ignoreCase: true, out var format))
        {
            owner.SaveFormat = format;
        }

        owner.FrameAccuracyTolerance = settings.FrameAccuracyTolerance;
        owner.ShowRepeatingFrameDecimals = settings.ShowRepeatingFrameDecimals;
        var frameDisplayMode = (Core.Editing.FrameDisplayMode)FrameDisplayModes.ParseOrDefault(settings.FrameDisplayMode);
        owner.ApplyEditingOptions(new ChapterEditingOptions(
            DeleteRowsTimingModes.ParseOrDefault(settings.DeleteRowsTimingMode) == DeleteRowsTimingMode.Preserve
                ? ChapterTool.Core.Editing.DeleteRowsTimingMode.Preserve
                : ChapterTool.Core.Editing.DeleteRowsTimingMode.Normalize,
            frameDisplayMode,
            FrameDisplayModes.NormalizeDecimalPlaces(settings.FrameDecimalPlaces)));
        owner.RoundFrames = frameDisplayMode == Core.Editing.FrameDisplayMode.Round;
        owner.XmlLanguage = string.IsNullOrWhiteSpace(settings.DefaultXmlLanguage) ? "und" : settings.DefaultXmlLanguage;
        owner.EmitBom = settings.EmitBom;
        owner.OutputTextEncoding = OutputTextEncodings.ParseOrDefault(settings.OutputTextEncoding);
        owner.NotifyStateChanged();
    }
}

/// <summary>
/// Export format port backed by workspace export preferences.
/// Uses ViewModel property setters so bindable notifications stay correct.
/// </summary>
public sealed class ExportPreferencePortAdapter(MainWindowViewModel owner) : IExportPreferencePort
{
    public int SaveFormatIndex
    {
        get => owner.SaveFormatIndex;
        set => owner.SaveFormatIndex = value;
    }

    public ChapterExportFormat SaveFormat
    {
        get => owner.SaveFormat;
        set => owner.SaveFormat = value;
    }
}

/// <summary>
/// Naming mode port backed by explicit workspace operation drafts through ViewModel setters.
/// </summary>
public sealed class NamingPreferencePortAdapter(MainWindowViewModel owner) : INamingPreferencePort
{
    public bool AutoGenerateNames
    {
        get => owner.AutoGenerateNames;
        set => owner.AutoGenerateNames = value;
    }

    public bool UseTemplateNames
    {
        get => owner.UseTemplateNames;
        set => owner.UseTemplateNames = value;
    }
}

/// <summary>
/// Chapter edit port that applies frame shifts through the clip editing coordinator.
/// </summary>
public sealed class ChapterEditPortAdapter(MainWindowViewModel owner) : IChapterEditPort
{
    public async ValueTask ShiftFramesForwardAsync(int frames, CancellationToken cancellationToken = default)
    {
        if (owner.CurrentChapterSet is null)
        {
            return;
        }

        var preview = owner.ClipEditingCoordinator.ShiftFramesForward(frames, owner.ComputationFrameRate);
        var outcome = await owner.ClipEditingCoordinator.ApplyCandidateAsync(preview, cancellationToken);
        owner.ApplyContentOutcome(outcome, $"Shift frames forward: frames={frames}");
    }
}

public sealed class ChapterContentOperationPortAdapter(MainWindowViewModel owner) : IChapterContentOperationPort
{
    public bool CanPrepareExpression => owner.CurrentChapterSet is not null;

    public ChapterContentPreview PrepareExpression(string expression) => owner.PrepareExpressionOperation(expression);

    public ChapterContentPreview PrepareTemplateNames(bool autoGenerateNames, bool useTemplateNames) =>
        owner.PrepareTemplateNamesOperation(autoGenerateNames, useTemplateNames);

    public ChapterContentPreview PrepareContentOptions() => owner.PrepareContentOptionsOperation();

    public ChapterContentPreview PrepareFrameShift(int frames) => owner.ClipEditingCoordinator.ShiftFramesForward(frames,
        owner.ComputationFrameRate);

    public ChapterContentPreview PrepareFrameRateConversion(FrameRateValue sourceFps, FrameRateValue targetFps) => owner.PrepareFrameRateOperation(sourceFps, targetFps);

    public async ValueTask<TransactionOutcome> ApplyAsync(ChapterContentPreview preview, CancellationToken cancellationToken = default)
    {
        var outcome = await owner.ApplyContentPreviewAsync(preview, cancellationToken);
        return outcome;
    }

    public void Cancel(ChapterContentPreview preview) => owner.CancelContentPreview(preview);
}

public sealed class MainShellNotificationPort(MainWindowViewModel owner) : IMainShellNotificationPort
{
    public void RefreshExpressionFields()
    {
        owner.NotifyPropertyChanged(nameof(MainWindowViewModel.Expression));
        owner.NotifyPropertyChanged(nameof(MainWindowViewModel.ExpressionPresetId));
        owner.NotifyPropertyChanged(nameof(MainWindowViewModel.ExpressionSourceName));
    }

    public void RefreshRows() => owner.RefreshRowsFromPort();

    public void RefreshStatus() => owner.NotifyStateChanged();
}
