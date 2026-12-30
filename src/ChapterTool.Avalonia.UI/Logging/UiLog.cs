using ChapterTool.Core.Editing;
using ChapterTool.Core.Exporting;
using ChapterTool.Core.Session;
using ChapterTool.Core.Transform;
using Microsoft.Extensions.Logging;

namespace ChapterTool.Avalonia.UI.Logging;

/// <summary>
/// Source-generated, strongly typed UI log events. Each call writes a single formatted
/// English message and its structured parameters to both Serilog and the in-app log panel.
/// </summary>
internal static partial class UiLog
{
    [LoggerMessage(
        EventId = 1001,
        Level = LogLevel.Information,
        EventName = "Load.Skipped",
        Message = "Load source skipped: no source selected (displayName='{DisplayName}')")]
    public static partial void LoadSourceSkipped(this ILogger logger, string displayName);

    [LoggerMessage(
        EventId = 1002,
        Level = LogLevel.Information,
        EventName = "Load.Start",
        Message = "Loading source: path='{Path}' (displayName='{DisplayName}')")]
    public static partial void LoadingSource(this ILogger logger, string path, string displayName);

    [LoggerMessage(
        EventId = 1101,
        Level = LogLevel.Information,
        EventName = "Append.Skipped",
        Message = "Append MPLS skipped: no active MPLS group")]
    public static partial void AppendSkipped(this ILogger logger);

    [LoggerMessage(
        EventId = 1102,
        Level = LogLevel.Information,
        EventName = "Append.Start",
        Message = "Appending MPLS: path='{Path}', displayName='{DisplayName}', currentEntries={CurrentEntries}, currentChapters={CurrentChapters}")]
    public static partial void AppendingSource(
        this ILogger logger,
        string path,
        string displayName,
        int currentEntries,
        int currentChapters);

    [LoggerMessage(
        EventId = 1201,
        Level = LogLevel.Information,
        EventName = "Save.Start",
        Message = "Saving chapters: format={Format}, directory='{Directory}', source='{Source}', chapters={Chapters}, expression='{Expression}', xmlLanguage='{XmlLanguage}', encoding={Encoding}, bom={Bom}")]
    public static partial void SavingChapters(
        this ILogger logger,
        ChapterExportFormat format,
        string directory,
        string source,
        int chapters,
        string expression,
        string xmlLanguage,
        OutputTextEncoding encoding,
        bool bom);

    [LoggerMessage(
        EventId = 1301,
        Level = LogLevel.Information,
        EventName = "Edit.SelectSource",
        Message = "Selected source option: index={Index}, label='{Label}', source='{Source}', sourceType={SourceType}, chapters={Chapters}, fps={Fps}")]
    public static partial void SourceOptionSelected(
        this ILogger logger,
        int index,
        string label,
        string source,
        string sourceType,
        int chapters,
        string fps);

    [LoggerMessage(
        EventId = 1302,
        Level = LogLevel.Information,
        EventName = "Edit.Combine",
        Message = "{Action}: chapters {Before} -> {After}")]
    public static partial void ChaptersCombinedOrSplit(this ILogger logger, string action, int before, int after);

    [LoggerMessage(
        EventId = 1303,
        Level = LogLevel.Warning,
        EventName = "Edit.Rejected",
        Message = "{Action} rejected: {Status} (outcome={Outcome})")]
    public static partial void EditRejected(this ILogger logger, string action, string status, TransactionOutcomeKind outcome);

    [LoggerMessage(
        EventId = 1304,
        Level = LogLevel.Information,
        EventName = "Edit.Applied",
        Message = "{Action}: chapters={Chapters}, outcome={Outcome}")]
    public static partial void EditApplied(this ILogger logger, string action, int chapters, TransactionOutcomeKind outcome);

    [LoggerMessage(
        EventId = 1305,
        Level = LogLevel.Information,
        EventName = "Edit.ConvertFps",
        Message = "Convert to current FPS: option='{Option}', source={SourceFps}, target={TargetFps}, chapters {Before} -> {After}")]
    public static partial void FpsConverted(
        this ILogger logger,
        string option,
        string sourceFps,
        string targetFps,
        int before,
        int after);

    [LoggerMessage(
        EventId = 1306,
        Level = LogLevel.Information,
        EventName = "Edit.FrameInfo",
        Message = "Frame info updated: option={Option}, fps={Fps}, round={Round}, chapters={Chapters}, autoDetected={AutoDetected}, confidence={Confidence}")]
    public static partial void FrameInfoUpdated(
        this ILogger logger,
        string option,
        string fps,
        bool round,
        int chapters,
        bool autoDetected,
        string? confidence);

    [LoggerMessage(
        EventId = 1307,
        Level = LogLevel.Information,
        EventName = "Edit.LuaLoaded",
        Message = "Lua expression script loaded: path='{Path}'")]
    public static partial void LuaScriptLoaded(this ILogger logger, string path);

    [LoggerMessage(
        EventId = 1401,
        Level = LogLevel.Information,
        EventName = "Zones.Created",
        Message = "Create zones: selectedRows={SelectedRows}, chapters={Chapters}, zones={Zones}")]
    public static partial void ZonesCreated(this ILogger logger, int selectedRows, int chapters, int zones);

    [LoggerMessage(
        EventId = 1501,
        Level = LogLevel.Warning,
        EventName = "Open.ShellUnavailable",
        Message = "Open related media skipped: shell unavailable (reference='{Reference}')")]
    public static partial void OpenMediaShellUnavailable(this ILogger logger, string reference);

    [LoggerMessage(
        EventId = 1502,
        Level = LogLevel.Warning,
        EventName = "Open.NotFound",
        Message = "Related media not found: reference='{Reference}', resolved='{Resolved}' (status='{Status}')")]
    public static partial void RelatedMediaNotFound(this ILogger logger, string reference, string resolved, string status);

    [LoggerMessage(
        EventId = 1503,
        Level = LogLevel.Information,
        EventName = "Open.Succeeded",
        Message = "Opened related media: path='{Path}' (status='{Status}')")]
    public static partial void RelatedMediaOpened(this ILogger logger, string path, string status);

    [LoggerMessage(
        EventId = 1601,
        Level = LogLevel.Warning,
        EventName = "Template.Empty",
        Message = "Failed to load chapter name template from '{Path}': file is empty")]
    public static partial void TemplateEmpty(this ILogger logger, string path);

    [LoggerMessage(
        EventId = 1602,
        Level = LogLevel.Information,
        EventName = "Template.Loaded",
        Message = "Loaded chapter name template '{Name}'")]
    public static partial void TemplateLoaded(this ILogger logger, string name);

    [LoggerMessage(
        EventId = 1603,
        Level = LogLevel.Warning,
        EventName = "Template.LoadFailed",
        Message = "Failed to load chapter name template from '{Path}': {Reason}")]
    public static partial void TemplateLoadFailed(this ILogger logger, Exception exception, string path, string reason);

    [LoggerMessage(
        EventId = 1701,
        Level = LogLevel.Information,
        EventName = "Settings.Loaded",
        Message = "Settings loaded: savingPath='{SavingPath}', language='{Language}', defaultSaveFormat={DefaultSaveFormat}, frameDisplay={FrameDisplay}, frameAccuracy={FrameAccuracy}, xmlLanguage='{XmlLanguage}'")]
    public static partial void SettingsLoaded(
        this ILogger logger,
        string savingPath,
        string language,
        ChapterExportFormat defaultSaveFormat,
        FrameDisplayMode frameDisplay,
        decimal frameAccuracy,
        string xmlLanguage);

    [LoggerMessage(
        EventId = 1702,
        Level = LogLevel.Information,
        EventName = "Settings.LanguageChanged",
        Message = "Language set to {Language}")]
    public static partial void LanguageChanged(this ILogger logger, string language);

    [LoggerMessage(
        EventId = 1801,
        Level = LogLevel.Error,
        EventName = "Close.ExportFailed",
        Message = "Export requested before closing the desktop window failed: {Reason}")]
    public static partial void CloseExportFailed(this ILogger logger, string reason);

    [LoggerMessage(
        EventId = 1901,
        Level = LogLevel.Warning,
        EventName = "UI.HostEffectFailed",
        Message = "{Message}")]
    public static partial void HostEffectFailed(this ILogger logger, Exception exception, string message);

    [LoggerMessage(
        EventId = 1999,
        Level = LogLevel.Error,
        EventName = "UI.UnhandledException",
        Message = "Unexpected UI operation failure: {ErrorMessage}")]
    public static partial void UnexpectedUiFailure(this ILogger logger, Exception exception, string errorMessage);
}
