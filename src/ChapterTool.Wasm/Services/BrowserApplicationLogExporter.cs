using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using ChapterTool.Contracts.PlatformPorts;

namespace ChapterTool.Wasm.Services;

[SupportedOSPlatform("browser")]
public sealed class BrowserApplicationLogExporter : IApplicationLogExporter
{
    private readonly TimeProvider timeProvider;
    private readonly IBrowserInterop interop;

    public BrowserApplicationLogExporter(TimeProvider? timeProvider = null, IBrowserInterop? interop = null)
    {
        this.timeProvider = timeProvider ?? TimeProvider.System;
        this.interop = interop ?? new BrowserInterop();
    }

    public async ValueTask<ApplicationLogExportResult> ExportAsync(
        ApplicationLogExportRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Entries);
        cancellationToken.ThrowIfCancellationRequested();
        var capturedEntries = request.Entries.ToArray();

        try
        {
            var format = request.Format switch
            {
                LogExportFormat.Json => ("json", "application/json;charset=utf-8", ApplicationLogSerializer.FormatEntriesJson(capturedEntries)),
                LogExportFormat.Csv => ("csv", "text/csv;charset=utf-8", ApplicationLogSerializer.FormatEntriesCsv(capturedEntries)),
                _ => throw new ArgumentOutOfRangeException(nameof(request), "The log export format is unsupported.")
            };
            var bytes = new UTF8Encoding(false).GetBytes(format.Item3);
            var stamp = timeProvider.GetUtcNow().ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture);
            var fileName = $"chaptertool-export-{stamp}.{format.Item1}";
            await interop.DownloadLogAsync(fileName, bytes, format.Item2, cancellationToken);
            return ApplicationLogExportResult.Success(fileName);
        }
        catch (OperationCanceledException)
        {
            throw;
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
