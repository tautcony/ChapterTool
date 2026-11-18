using System.Buffers;
using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using ChapterTool.Contracts.PlatformPorts;

namespace ChapterTool.Avalonia.UI.ViewModels.Tools;

internal static class LogRawValueFormatter
{
    private static readonly JavaScriptEncoder RawJsonEncoder = JavaScriptEncoder.Create(UnicodeRanges.All);

    public static string Format(ApplicationLogEntry entry, string summary)
    {
        var raw = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["timestamp"] = entry.Timestamp.ToString("O", CultureInfo.InvariantCulture),
            ["level"] = entry.Level.ToString(),
            ["operation"] = NullIfEmpty(entry.Operation),
            ["category"] = NullIfEmpty(entry.Category),
            ["eventId"] = entry.EventId,
            ["eventName"] = NullIfEmpty(entry.EventName),
            ["message"] = summary,
            ["technicalDetail"] = NullIfEmpty(entry.TechnicalDetail),
            ["exception"] = NullIfEmpty(entry.ExceptionText),
            ["structuredState"] = NormalizeRawValue(entry.StructuredState, 0, new HashSet<object>(ReferenceEqualityComparer.Instance))
        };
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions
        {
            Encoder = RawJsonEncoder,
            Indented = true
        }))
        {
            WriteObject(writer, raw);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static void WriteObject(Utf8JsonWriter writer, IReadOnlyDictionary<string, object?> values)
    {
        writer.WriteStartObject();
        foreach (var (key, value) in values)
        {
            writer.WritePropertyName(key);
            WriteValue(writer, value);
        }

        writer.WriteEndObject();
    }

    private static void WriteValue(Utf8JsonWriter writer, object? value)
    {
        switch (value)
        {
            case null:
                writer.WriteNullValue();
                break;
            case string text:
                writer.WriteStringValue(text);
                break;
            case bool boolean:
                writer.WriteBooleanValue(boolean);
                break;
            case byte number:
                writer.WriteNumberValue((int)number);
                break;
            case sbyte number:
                writer.WriteNumberValue((int)number);
                break;
            case short number:
                writer.WriteNumberValue((int)number);
                break;
            case ushort number:
                writer.WriteNumberValue((int)number);
                break;
            case int number:
                writer.WriteNumberValue(number);
                break;
            case uint number:
                writer.WriteNumberValue(number);
                break;
            case long number:
                writer.WriteNumberValue(number);
                break;
            case ulong number:
                writer.WriteNumberValue(number);
                break;
            case float number:
                writer.WriteNumberValue(number);
                break;
            case double number:
                writer.WriteNumberValue(number);
                break;
            case decimal number:
                writer.WriteNumberValue(number);
                break;
            case IReadOnlyDictionary<string, object?> dictionary:
                WriteObject(writer, dictionary);
                break;
            case IEnumerable<object?> sequence:
                writer.WriteStartArray();
                foreach (var item in sequence)
                {
                    WriteValue(writer, item);
                }

                writer.WriteEndArray();
                break;
            default:
                writer.WriteStringValue(value.ToString());
                break;
        }
    }

    private static object? NormalizeRawValue(object? value, int depth, HashSet<object> path)
    {
        if (TryNormalizeScalar(value, out var scalar))
        {
            return scalar;
        }

        if (depth >= 32)
        {
            return "[depth limit]";
        }

        var runtimeType = value!.GetType();
        if (!runtimeType.IsValueType && !path.Add(value))
        {
            return "[cycle]";
        }

        try
        {
            return NormalizeContainer(value, depth, path);
        }
        finally
        {
            if (!runtimeType.IsValueType)
            {
                path.Remove(value);
            }
        }
    }

    private static bool TryNormalizeScalar(object? value, out object? normalized)
    {
        if (value is null || value is string || value is bool || IsNumeric(value))
        {
            normalized = value;
            return true;
        }

        switch (value)
        {
            case DateTime dateTime:
                normalized = dateTime.ToString("O", CultureInfo.InvariantCulture);
                return true;
            case DateTimeOffset dateTimeOffset:
                normalized = dateTimeOffset.ToString("O", CultureInfo.InvariantCulture);
                return true;
            case char or Enum or Guid or Uri or TimeSpan:
                normalized = value.ToString();
                return true;
            default:
                normalized = null;
                return false;
        }
    }

    private static bool IsNumeric(object value) => value switch
    {
        byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal => true,
        _ => false
    };

    private static object? NormalizeContainer(object value, int depth, HashSet<object> path) => value switch
    {
        IReadOnlyDictionary<string, object?> readOnlyDictionary => readOnlyDictionary.ToDictionary(
            static pair => pair.Key,
            pair => NormalizeRawValue(pair.Value, depth + 1, path),
            StringComparer.Ordinal),
        IDictionary dictionary => NormalizeDictionary(dictionary, depth, path),
        IEnumerable enumerable => enumerable.Cast<object?>()
            .Select(item => NormalizeRawValue(item, depth + 1, path))
            .ToList(),
        _ => value.ToString()
    };

    private static Dictionary<string, object?> NormalizeDictionary(IDictionary dictionary, int depth, HashSet<object> path)
    {
        var normalized = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (DictionaryEntry item in dictionary)
        {
            normalized[item.Key?.ToString() ?? string.Empty] = NormalizeRawValue(item.Value, depth + 1, path);
        }

        return normalized;
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
