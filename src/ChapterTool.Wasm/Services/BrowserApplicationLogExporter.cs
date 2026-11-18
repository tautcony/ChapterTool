using System.Buffers;
using System.Collections;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Encodings.Web;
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
                LogExportFormat.Json => ("json", "application/json;charset=utf-8", SerializeJson(capturedEntries)),
                LogExportFormat.Csv => ("csv", "text/csv;charset=utf-8", SerializeCsv(capturedEntries)),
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

    private static string SerializeJson(IReadOnlyList<ApplicationLogEntry> entries)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            Indented = true
        }))
        {
            writer.WriteStartArray();
            foreach (var entry in entries.OrderBy(static entry => entry.Timestamp))
            {
                var activeValues = new HashSet<object>(ReferenceEqualityComparer.Instance);
                writer.WriteStartObject();
                writer.WriteString("timestamp", entry.Timestamp.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
                writer.WriteString("level", entry.Level.ToString());
                writer.WriteString("message", entry.Message);
                WriteNullableString(writer, "category", entry.Category);
                writer.WriteNumber("eventId", entry.EventId);
                WriteNullableString(writer, "eventName", entry.EventName);
                WriteNullableString(writer, "operation", entry.Operation);
                WriteNullableString(writer, "technicalDetail", entry.TechnicalDetail);
                WriteNullableString(writer, "exception", entry.ExceptionText);
                writer.WritePropertyName("arguments");
                WriteValues(writer, entry.Arguments, 0, activeValues);
                writer.WritePropertyName("structuredState");
                WriteValues(writer, entry.StructuredState, 0, activeValues);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static void WriteNullableString(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is null)
        {
            writer.WriteNull(name);
        }
        else
        {
            writer.WriteString(name, value);
        }
    }

    private static void WriteValues(
        Utf8JsonWriter writer,
        IReadOnlyDictionary<string, object?>? values,
        int depth,
        HashSet<object> activeValues)
    {
        if (values is null)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStartObject();
        foreach (var (name, value) in values)
        {
            writer.WritePropertyName(name);
            WriteValue(writer, value, depth + 1, activeValues);
        }

        writer.WriteEndObject();
    }

    private static void WriteValue(Utf8JsonWriter writer, object? value, int depth, HashSet<object> activeValues)
    {
        if (value is null)
        {
            writer.WriteNullValue();
            return;
        }

        if (depth >= 32)
        {
            writer.WriteStringValue("[depth limit]");
            return;
        }

        switch (value)
        {
            case string text:
                writer.WriteStringValue(text);
                return;
            case bool boolean:
                writer.WriteBooleanValue(boolean);
                return;
            case byte number:
                writer.WriteNumberValue(number);
                return;
            case sbyte number:
                writer.WriteNumberValue(number);
                return;
            case short number:
                writer.WriteNumberValue(number);
                return;
            case ushort number:
                writer.WriteNumberValue(number);
                return;
            case int number:
                writer.WriteNumberValue(number);
                return;
            case uint number:
                writer.WriteNumberValue(number);
                return;
            case long number:
                writer.WriteNumberValue(number);
                return;
            case ulong number:
                writer.WriteNumberValue(number);
                return;
            case float number:
                writer.WriteNumberValue(number);
                return;
            case double number:
                writer.WriteNumberValue(number);
                return;
            case decimal number:
                writer.WriteNumberValue(number);
                return;
            case DateTime dateTime:
                writer.WriteStringValue(dateTime);
                return;
            case DateTimeOffset dateTimeOffset:
                writer.WriteStringValue(dateTimeOffset);
                return;
            case IReadOnlyDictionary<string, object?> dictionary:
                if (!activeValues.Add(dictionary))
                {
                    writer.WriteStringValue("[cycle]");
                    return;
                }

                try
                {
                    WriteValues(writer, dictionary, depth, activeValues);
                }
                finally
                {
                    activeValues.Remove(dictionary);
                }

                return;
            case IEnumerable<KeyValuePair<string, object?>> pairs:
                WriteValue(writer, pairs.ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.Ordinal), depth, activeValues);
                return;
            case IEnumerable sequence:
                if (!activeValues.Add(sequence))
                {
                    writer.WriteStringValue("[cycle]");
                    return;
                }

                try
                {
                    writer.WriteStartArray();
                    foreach (var item in sequence)
                    {
                        WriteValue(writer, item, depth + 1, activeValues);
                    }

                    writer.WriteEndArray();
                }
                finally
                {
                    activeValues.Remove(sequence);
                }

                return;
            default:
                writer.WriteStringValue(value.ToString());
                return;
        }
    }

    private static string SerializeCsv(IReadOnlyList<ApplicationLogEntry> entries)
    {
        var builder = new StringBuilder();
        builder.Append("timestamp,level,message,category,eventId,eventName,operation,technicalDetail,exception\r\n");
        foreach (var entry in entries.OrderBy(static entry => entry.Timestamp))
        {
            var values = new[]
            {
                entry.Timestamp.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
                entry.Level.ToString(),
                entry.Message,
                entry.Category ?? string.Empty,
                entry.EventId.ToString(CultureInfo.InvariantCulture),
                entry.EventName ?? string.Empty,
                entry.Operation ?? string.Empty,
                entry.TechnicalDetail ?? string.Empty,
                entry.ExceptionText ?? string.Empty
            };
            builder.AppendJoin(',', values.Select(QuoteCsv));
            builder.Append("\r\n");
        }

        return builder.ToString();
    }

    private static string QuoteCsv(string value) =>
        value.IndexOfAny([',', '"', '\r', '\n']) >= 0
            ? $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\""
            : value;
}
