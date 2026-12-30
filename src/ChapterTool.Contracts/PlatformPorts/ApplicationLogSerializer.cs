using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace ChapterTool.Contracts.PlatformPorts;

/// <summary>
/// Shared, reflection-free, trimming-safe JSON and CSV serializer for <see cref="ApplicationLogEntry"/>.
/// Used by the desktop file exporter, browser download exporter, and in-app Raw inspector view.
/// </summary>
public static class ApplicationLogSerializer
{
    private static readonly JavaScriptEncoder JsonEncoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping;

    public static string FormatEntryJson(ApplicationLogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = CreateWriter(buffer))
        {
            WriteEntry(writer, entry);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    public static string FormatEntriesJson(IReadOnlyList<ApplicationLogEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = CreateWriter(buffer))
        {
            writer.WriteStartArray();
            foreach (var entry in entries.OrderBy(static item => item.Timestamp))
            {
                WriteEntry(writer, entry);
            }

            writer.WriteEndArray();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    public static string FormatEntriesCsv(IReadOnlyList<ApplicationLogEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var builder = new StringBuilder();
        builder.Append("timestamp,level,message,category,eventId,eventName,detail,exception\r\n");
        foreach (var entry in entries.OrderBy(static item => item.Timestamp))
        {
            var values = new[]
            {
                entry.Timestamp.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
                entry.Level.ToString(),
                entry.Message,
                entry.Category ?? string.Empty,
                entry.Event.Id.ToString(CultureInfo.InvariantCulture),
                entry.Event.Name ?? string.Empty,
                entry.Detail ?? string.Empty,
                entry.Exception ?? string.Empty
            };
            builder.AppendJoin(',', values.Select(QuoteCsv));
            builder.Append("\r\n");
        }

        return builder.ToString();
    }

    private static Utf8JsonWriter CreateWriter(ArrayBufferWriter<byte> buffer) =>
        new(buffer, new JsonWriterOptions
        {
            Encoder = JsonEncoder,
            Indented = true
        });

    private static void WriteEntry(Utf8JsonWriter writer, ApplicationLogEntry entry)
    {
        writer.WriteStartObject();
        writer.WriteString("timestamp", entry.Timestamp.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        writer.WriteString("level", entry.Level.ToString());
        writer.WriteString("message", entry.Message);
        WriteNullableString(writer, "category", entry.Category);
        writer.WriteNumber("eventId", entry.Event.Id);
        WriteNullableString(writer, "eventName", entry.Event.Name);
        WriteNullableString(writer, "detail", NullIfEmpty(entry.Detail));
        WriteNullableString(writer, "exception", NullIfEmpty(entry.Exception));
        writer.WritePropertyName("properties");
        WriteProperties(writer, entry.Properties);
        writer.WriteEndObject();
    }

    private static void WriteProperties(Utf8JsonWriter writer, IReadOnlyList<LogProperty>? properties)
    {
        writer.WriteStartObject();
        if (properties is not null)
        {
            foreach (var property in properties)
            {
                writer.WritePropertyName(property.Name);
                WriteValue(writer, property.Value);
            }
        }

        writer.WriteEndObject();
    }

    private static void WriteValue(Utf8JsonWriter writer, LogValue value)
    {
        switch (value.Kind)
        {
            case LogValueKind.Null:
                writer.WriteNullValue();
                break;
            case LogValueKind.Boolean:
                writer.WriteBooleanValue(value.BooleanValue);
                break;
            case LogValueKind.Integer:
                writer.WriteNumberValue(value.IntegerValue);
                break;
            case LogValueKind.Float:
                writer.WriteNumberValue(value.FloatValue);
                break;
            case LogValueKind.Decimal:
                writer.WriteNumberValue(value.DecimalValue);
                break;
            case LogValueKind.String:
                writer.WriteStringValue(value.StringValue);
                break;
            case LogValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in value.ArrayValue)
                {
                    WriteValue(writer, item);
                }

                writer.WriteEndArray();
                break;
            case LogValueKind.Object:
                WriteProperties(writer, value.ObjectValue);
                break;
            default:
                writer.WriteNullValue();
                break;
        }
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

    private static string? NullIfEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string QuoteCsv(string value) =>
        value.IndexOfAny([',', '"', '\r', '\n']) >= 0
            ? $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\""
            : value;
}
