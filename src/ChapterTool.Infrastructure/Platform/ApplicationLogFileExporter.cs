using System.Globalization;
using System.Text;
using System.Text.Json;
using ChapterTool.Contracts.PlatformPorts;

namespace ChapterTool.Infrastructure.Platform;

public sealed class ApplicationLogFileExporter(string settingsDirectory, TimeProvider? timeProvider = null)
    : IApplicationLogExporter
{
    private readonly TimeProvider timeProvider = timeProvider ?? TimeProvider.System;

    public async ValueTask<ApplicationLogExportResult> ExportAsync(
        ApplicationLogExportRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        try
        {
            var directory = Path.Combine(settingsDirectory, "logs");
            Directory.CreateDirectory(directory);
            var extension = request.Format == LogExportFormat.Json ? "json" : "csv";
            var stamp = timeProvider.GetUtcNow().ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture);
            var path = Path.Combine(directory, $"chaptertool-export-{stamp}.{extension}");
            var content = request.Format == LogExportFormat.Json
                ? ApplicationLogSerializer.FormatEntriesJson(request.Entries)
                : ApplicationLogSerializer.FormatEntriesCsv(request.Entries);
            await File.WriteAllTextAsync(path, content, new UTF8Encoding(false), cancellationToken);
            return ApplicationLogExportResult.Success(path);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or NotSupportedException
            or ArgumentException
            or System.Security.SecurityException
            or JsonException
            or InvalidOperationException)
        {
            return ApplicationLogExportResult.Failure(exception.Message);
        }
    }
}
