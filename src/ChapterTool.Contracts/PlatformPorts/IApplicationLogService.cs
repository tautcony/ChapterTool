using System.Collections.Immutable;
using Microsoft.Extensions.Logging;

namespace ChapterTool.Contracts.PlatformPorts;

public interface IApplicationLogService
{
    event EventHandler<ApplicationLogEntry>? EntryAdded;

    /// <summary>Raised after the entry history has been cleared.</summary>
    event EventHandler? Cleared;

    IReadOnlyList<ApplicationLogEntry> Entries { get; }

    void Clear();
}

public enum LogExportFormat
{
    Json,
    Csv
}

public sealed record ApplicationLogExportRequest(
    LogExportFormat Format,
    IReadOnlyList<ApplicationLogEntry> Entries);

public sealed record ApplicationLogExportResult(bool Succeeded, string? Path, string? Error)
{
    public static ApplicationLogExportResult Success(string path) => new(true, path, null);

    public static ApplicationLogExportResult Failure(string error) => new(false, null, error);
}

public interface IApplicationLogExporter
{
    ValueTask<ApplicationLogExportResult> ExportAsync(
        ApplicationLogExportRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Single, orthogonal, acyclic log entry normalized once at the capture boundary.
/// </summary>
public sealed record ApplicationLogEntry(
    DateTimeOffset Timestamp,
    LogLevel Level,
    string Message,
    string? Category = null,
    EventId Event = default,
    string? Detail = null,
    string? Exception = null,
    IReadOnlyList<LogProperty>? Properties = null)
{
    public IReadOnlyList<LogProperty>? Properties
    {
        get;
        init => field = value?.ToImmutableArray();
    } = Properties?.ToImmutableArray();
}
