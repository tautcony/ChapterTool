using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using ChapterTool.Contracts.PlatformPorts;
using ChapterTool.Wasm.Services;
using Microsoft.Extensions.Logging;

namespace ChapterTool.Wasm.Tests;

[SupportedOSPlatform("browser")]
public sealed class BrowserApplicationLogExporterTests
{
    private static readonly DateTimeOffset ExportTime = new(2025, 5, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task JsonExportDownloadsOnlyCapturedEntriesWithUnicodeAndExpectedParameters()
    {
        var interop = new FakeBrowserInterop();
        var exporter = new BrowserApplicationLogExporter(new FixedTimeProvider(ExportTime), interop);
        var boundedEntries = new[]
        {
            Entry(ExportTime.AddMinutes(-1), "已筛除的日志"),
            Entry(ExportTime.AddMinutes(2), "包含的较晚日志"),
            Entry(ExportTime, "包含的日志 😀", LogLevel.Warning) with
            {
                Properties = [new("value", LogValue.From(double.NaN))]
            }
        };

        var capturedFilteredEntries = new[] { boundedEntries[1], boundedEntries[2] };
        var result = await exporter.ExportAsync(new ApplicationLogExportRequest(LogExportFormat.Json, capturedFilteredEntries));

        Assert.True(result.Succeeded);
        Assert.Equal("chaptertool-export-20250501-120000-0000000.json", interop.DownloadFileName);
        Assert.Equal("application/json;charset=utf-8", interop.DownloadMediaType);
        Assert.NotNull(interop.DownloadContent);
        using var document = JsonDocument.Parse(interop.DownloadContent);
        var entries = document.RootElement.EnumerateArray().ToArray();
        Assert.Equal("NaN", entries[0].GetProperty("properties").GetProperty("value").GetString());
        Assert.Equal(2, entries.Length);
        Assert.Equal("包含的日志 😀", entries[0].GetProperty("message").GetString());
        Assert.Equal("包含的较晚日志", entries[1].GetProperty("message").GetString());
        Assert.Equal("Warning", entries[0].GetProperty("level").GetString());
        Assert.DoesNotContain(entries, entry => entry.GetProperty("message").GetString() == "已筛除的日志");
    }

    [Fact]
    public async Task CsvExportUsesRfc4180QuotingAndPassesUtf8DownloadBytes()
    {
        var interop = new FakeBrowserInterop();
        var exporter = new BrowserApplicationLogExporter(new FixedTimeProvider(ExportTime), interop);
        var entries = new[]
        {
            Entry(ExportTime, "first, \"quoted\"\n第二行")
        };

        var result = await exporter.ExportAsync(new ApplicationLogExportRequest(LogExportFormat.Csv, entries));
        var csv = Encoding.UTF8.GetString(Assert.IsType<byte[]>(interop.DownloadContent));

        Assert.True(result.Succeeded);
        Assert.Equal("chaptertool-export-20250501-120000-0000000.csv", interop.DownloadFileName);
        Assert.Equal("text/csv;charset=utf-8", interop.DownloadMediaType);
        Assert.Contains("\"first, \"\"quoted\"\"\n第二行\"", csv, StringComparison.Ordinal);
        Assert.Contains("第二行", csv, StringComparison.Ordinal);
        Assert.Contains("downloadLog", interop.Calls);
    }

    [Fact]
    public async Task DownloadFailureReturnsFailureAndCancellationPropagates()
    {
        var interop = new FakeBrowserInterop { DownloadException = new IOException("download denied") };
        var exporter = new BrowserApplicationLogExporter(new FixedTimeProvider(ExportTime), interop);

        var failed = await exporter.ExportAsync(new ApplicationLogExportRequest(LogExportFormat.Json, []));
        Assert.False(failed.Succeeded);
        Assert.Contains("download denied", failed.Error, StringComparison.Ordinal);

        interop.DownloadException = null;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await exporter.ExportAsync(
                new ApplicationLogExportRequest(LogExportFormat.Json, []),
                new CancellationToken(canceled: true)));
    }

    private static ApplicationLogEntry Entry(DateTimeOffset timestamp, string message, LogLevel level = LogLevel.Information) =>
        new(timestamp, level, message, Category: "ChapterTool.Catégorie", Event: new EventId(12, "Test"));

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

}
