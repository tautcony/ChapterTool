using System.Text.RegularExpressions;
using ChapterTool.Avalonia.UI.Localization;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Contracts.PlatformPorts;
using ChapterTool.Core.Diagnostics;
using ChapterTool.Core.Importing;
using ChapterTool.Core.Models;
using ChapterTool.Core.Transform;
using Microsoft.Extensions.Logging;

namespace ChapterTool.Avalonia.UI.Workflows;

/// <summary>
/// Owns localized status/progress rendering and rich structured diagnostic/import logging for the main shell.
/// </summary>
internal sealed partial class StatusDiagnosticsPresenter(
    IAppLocalizer localizer,
    ILogger logger,
    IChapterTimeFormatter timeFormatter,
    Action<string> setStatusText)
{
    private LocalizedMessage? statusMessage;
    private LocalizedMessage? progressMessage;

    public ILogger Logger => logger;

    public void SetStatus(string? key, params (string Name, object? Value)[] arguments)
    {
        statusMessage = key is null ? null : Message(key, arguments);
        setStatusText(statusMessage is null ? string.Empty : localizer.Format(statusMessage));
    }

    public void SetStatus(string? key, ChapterDiagnostic? diagnostic, params (string Name, object? Value)[] arguments)
    {
        if (diagnostic is not null)
        {
            statusMessage = null;
            setStatusText(LocalizeDiagnostic(diagnostic));
            return;
        }

        SetStatus(key, arguments);
    }

    public void SetProgress(ChapterImportProgressPhase? phase, params (string Name, object? Value)[] arguments)
    {
        statusMessage = null;
        progressMessage = phase is null ? null : Message(ProgressStatusKey(phase.Value), arguments);
        setStatusText(progressMessage is null ? string.Empty : localizer.Format(progressMessage));
    }

    public void ClearProgress() => progressMessage = null;

    public string LocalizeDiagnostic(ChapterDiagnostic diagnostic)
    {
        var key = $"Diagnostic.{diagnostic.DisplayCode}";
        if (!localizer.TryGetString(key, out var template))
        {
            return diagnostic.Message;
        }

        var arguments = diagnostic.Arguments?.ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.Ordinal)
            ?? new Dictionary<string, object?>(StringComparer.Ordinal);
        if (template.Contains("{message}", StringComparison.Ordinal) && !arguments.ContainsKey("message"))
        {
            arguments["message"] = diagnostic.Message;
        }

        return LocalizerRegex().Replace(localizer.Format(key, arguments), "[?]");
    }

    /// <summary>
    /// Logs an import result as a single summary entry with the multi-line overview in
    /// <see cref="RichLogState.Detail"/> and per-group/per-diagnostic records normalized
    /// into structured <see cref="LogProperty"/> entries.
    /// </summary>
    public void LogImportSummary(string operation, ChapterImportResult result)
    {
        var entryCount = result.Groups.Sum(static group => group.Entries.Count);
        var chapterCount = result.Groups.SelectMany(static group => group.Entries).Sum(static entry => entry.ChapterSet.Chapters.Count);
        var resultText = result.Success
            ? result.IsPartial ? "completed with partial results" : "completed"
            : "failed";
        var message = $"{operation} {resultText}: groups={result.Groups.Count}, entries={entryCount}, chapters={chapterCount}, diagnostics={result.Diagnostics.Count}";
        var overview = ImportOverview(result);
        var properties = new List<LogProperty>
        {
            new("result", LogValue.From(resultText)),
            new("success", LogValue.From(result.Success)),
            new("partial", LogValue.From(result.IsPartial)),
            new("groups", LogValue.From(result.Groups.Count)),
            new("entries", LogValue.From(entryCount)),
            new("chapters", LogValue.From(chapterCount)),
            new("diagnostics", LogValue.From(result.Diagnostics.Count)),
            new("importGroups", BuildImportGroupsValue(result)),
            new("importDiagnostics", BuildImportDiagnosticsValue(result.Diagnostics))
        };

        var level = result.Success ? LogLevel.Information : LogLevel.Error;
        var eventId = result.Success
            ? new EventId(1010, $"{operation}.Completed")
            : new EventId(1011, $"{operation}.Failed");
        logger.Log(level, eventId, new RichLogState(message, overview, properties), null, static (state, _) => state.Message);
    }

    public void LogDiagnostics(string operation, IReadOnlyList<ChapterDiagnostic> diagnostics)
    {
        foreach (var diagnostic in diagnostics)
        {
            var properties = new List<LogProperty>
            {
                new("code", LogValue.From(diagnostic.DisplayCode))
            };
            if (!string.IsNullOrWhiteSpace(diagnostic.Location))
            {
                properties.Add(new("location", LogValue.From(diagnostic.Location)));
            }
            if (diagnostic.Arguments is { Count: > 0 })
            {
                foreach (var (key, value) in diagnostic.Arguments)
                {
                    if (string.Equals(key, "code", StringComparison.Ordinal)
                        || string.Equals(key, "location", StringComparison.Ordinal)
                        || (string.Equals(key, "message", StringComparison.Ordinal)
                            && string.Equals(value?.ToString(), diagnostic.Message, StringComparison.Ordinal)))
                    {
                        continue;
                    }

                    properties.Add(new LogProperty(key, LogValue.FromObject(value)));
                }
            }

            var location = string.IsNullOrWhiteSpace(diagnostic.Location)
                ? string.Empty
                : $", location='{diagnostic.Location}'";
            var message = $"{operation} diagnostic: severity={diagnostic.Severity}, code={diagnostic.DisplayCode}{location}, message='{diagnostic.Message}'";
            var eventId = new EventId(2000 + (int)diagnostic.Severity, $"{operation}.Diagnostic");
            logger.Log(
                LogLevelFor(diagnostic.Severity),
                eventId,
                new RichLogState(message, diagnostic.Details, properties),
                null,
                static (state, _) => state.Message);
        }
    }

    public void RefreshLocalizedStatus()
    {
        if (statusMessage is not null)
        {
            setStatusText(localizer.Format(statusMessage));
        }
        else if (progressMessage is not null)
        {
            setStatusText(localizer.Format(progressMessage));
        }
    }

    public static LogLevel LogLevelFor(DiagnosticSeverity severity) => severity switch
    {
        DiagnosticSeverity.Error => LogLevel.Error,
        DiagnosticSeverity.Warning => LogLevel.Warning,
        _ => LogLevel.Information
    };

    private static string ImportOverview(ChapterImportResult result)
    {
        var lines = new List<string>();
        var index = 1;
        foreach (var entry in result.Groups.SelectMany(static group => group.Entries))
        {
            if (string.IsNullOrWhiteSpace(entry.ImportDisplayName))
            {
                continue;
            }

            if (lines.Count > 0)
            {
                lines.Add(string.Empty);
            }

            lines.Add($"{index++}) {entry.ImportDisplayName}");
            var chapterCount = entry.ChapterSet.Chapters.Count;
            lines.Add($"   - Chapters, {chapterCount} chapter{(chapterCount == 1 ? string.Empty : "s")}");
            if (entry.MediaTracks is { Count: > 0 })
            {
                lines.AddRange(entry.MediaTracks.Select(static track => $"   - {track.Summary}"));
                continue;
            }

            var format = ChapterImportFormats.DisplayName(entry.ChapterSet.ImportFormat);
            if (!string.IsNullOrWhiteSpace(format))
            {
                lines.Add($"   - Format, {format}");
            }

            if (entry.ChapterSet.FrameRate.IsKnown)
            {
                lines.Add($"   - FPS, {entry.ChapterSet.FrameRate.ToDecimal():0.###}");
            }
        }

        var diagnostics = result.Diagnostics
            .Select(static diagnostic => string.IsNullOrWhiteSpace(diagnostic.Message)
                ? $"- {diagnostic.Severity}"
                : $"- {diagnostic.Severity}: {diagnostic.Message}")
            .ToList();
        if (lines.Count > 0 && diagnostics.Count > 0)
        {
            lines.Add(string.Empty);
            lines.Add("Diagnostics:");
            lines.AddRange(diagnostics);
        }

        return string.Join(Environment.NewLine, lines);
    }

    private LogValue BuildImportGroupsValue(ChapterImportResult result)
    {
        var groups = new List<LogValue>(result.Groups.Count);
        for (var groupIndex = 0; groupIndex < result.Groups.Count; groupIndex++)
        {
            var group = result.Groups[groupIndex];
            var entries = new List<LogValue>(group.Entries.Count);
            for (var entryIndex = 0; entryIndex < group.Entries.Count; entryIndex++)
            {
                var entry = group.Entries[entryIndex];
                var info = entry.ChapterSet;
                var tracks = entry.MediaTracks?
                    .Select(static track => LogValue.FromObject(
                    [
                        new("kind", LogValue.From(track.Kind)),
                        new("summary", LogValue.From(track.Summary)),
                        new("codec", LogValue.From(track.Codec ?? string.Empty)),
                        new("format", LogValue.From(track.Format ?? string.Empty)),
                        new("language", LogValue.From(track.Language ?? string.Empty)),
                        new("channels", LogValue.From(track.Channels ?? string.Empty)),
                        new("sampleRate", LogValue.From(track.SampleRate ?? string.Empty)),
                        new("aspectRatio", LogValue.From(track.AspectRatio ?? string.Empty))
                    ]))
                    .ToList() ?? [];
                entries.Add(LogValue.FromObject(
                [
                    new("entryIndex", LogValue.From(entryIndex + 1)),
                    new("id", LogValue.From(entry.Id)),
                    new("label", LogValue.From(entry.DisplayName)),
                    new("importDisplayName", LogValue.From(entry.ImportDisplayName ?? string.Empty)),
                    new("source", LogValue.From(info.SourceName ?? string.Empty)),
                    new("sourceType", LogValue.From(ChapterImportFormats.DisplayName(info.ImportFormat))),
                    new("chapters", LogValue.From(info.Chapters.Count)),
                    new("duration", LogValue.From(timeFormatter.Format(info.Duration))),
                    new("fps", LogValue.From($"{info.FrameRate.ToDecimal():0.###}")),
                    new("mediaTracks", LogValue.FromArray(tracks))
                ]));
            }

            groups.Add(LogValue.FromObject(
            [
                new("groupIndex", LogValue.From(groupIndex + 1)),
                new("sourcePath", LogValue.From(group.SourcePath)),
                new("defaultEntryIndex", LogValue.From(group.DefaultEntryIndex)),
                new("entries", LogValue.FromArray(entries))
            ]));
        }

        return LogValue.FromArray(groups);
    }

    private static LogValue BuildImportDiagnosticsValue(IReadOnlyList<ChapterDiagnostic> diagnostics) =>
        LogValue.FromArray(diagnostics
            .Select(static diagnostic => LogValue.FromObject(
            [
                new("severity", LogValue.From(diagnostic.Severity.ToString())),
                new("code", LogValue.From(diagnostic.DisplayCode)),
                new("message", LogValue.From(diagnostic.Message)),
                new("location", LogValue.From(diagnostic.Location ?? string.Empty)),
                new("details", LogValue.From(diagnostic.Details ?? string.Empty)),
                new("arguments", LogValue.FromObject(diagnostic.Arguments))
            ]))
            .ToList());

    private static LocalizedMessage Message(string key, (string Name, object? Value)[] arguments) =>
        new(key, arguments.ToDictionary(static item => item.Name, static item => item.Value, StringComparer.Ordinal));

    private static string ProgressStatusKey(ChapterImportProgressPhase phase) => phase switch
    {
        ChapterImportProgressPhase.LoadingSource => "Status.LoadingSource",
        ChapterImportProgressPhase.ValidatingSource => "Status.LoadingSource.Validate",
        ChapterImportProgressPhase.DiscoveringTitles => "Status.LoadingSource.Discover",
        ChapterImportProgressPhase.ExportingChapters => "Status.LoadingSource.Export",
        ChapterImportProgressPhase.ParsingChapters => "Status.LoadingSource.Parse",
        _ => "Status.LoadingSource"
    };

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex LocalizerRegex();
}
