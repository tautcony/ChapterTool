using System.Collections;
using System.Collections.Immutable;
using System.Globalization;

namespace ChapterTool.Contracts.PlatformPorts;

public readonly record struct LogProperty(string Name, LogValue Value);

public enum LogValueKind
{
    Null,
    Boolean,
    Integer,
    Float,
    Decimal,
    String,
    Array,
    Object
}

/// <summary>
/// Closed, immutable, acyclic, trimming-safe value tree for structured log properties.
/// Runtime object graphs are normalized exactly once through <see cref="FromObject(object)"/>.
/// </summary>
public sealed class LogValue
{
    private const int MaxDepth = 32;
    private const int MaxSearchValues = 4096;

    public static readonly LogValue Null = new(LogValueKind.Null, null);
    public static readonly LogValue True = new(LogValueKind.Boolean, true);
    public static readonly LogValue False = new(LogValueKind.Boolean, false);

    private readonly object? value;

    private LogValue(LogValueKind kind, object? value)
    {
        Kind = kind;
        this.value = value;
    }

    public LogValueKind Kind { get; }

    public bool IsScalar => Kind is not (LogValueKind.Array or LogValueKind.Object);

    public bool BooleanValue => (bool)value!;

    public long IntegerValue => (long)value!;

    public double FloatValue => (double)value!;

    public decimal DecimalValue => (decimal)value!;

    public string StringValue => (string)value!;

    public IReadOnlyList<LogValue> ArrayValue => (IReadOnlyList<LogValue>)value!;

    public IReadOnlyList<LogProperty> ObjectValue => (IReadOnlyList<LogProperty>)value!;

    public static LogValue From(bool value) => value ? True : False;

    public static LogValue From(long value) => new(LogValueKind.Integer, value);

    public static LogValue From(double value) => double.IsFinite(value)
        ? new(LogValueKind.Float, value)
        : From(value.ToString(CultureInfo.InvariantCulture));

    public static LogValue From(decimal value) => new(LogValueKind.Decimal, value);

    public static LogValue From(string? value) => value is null ? Null : new(LogValueKind.String, value);

    public static LogValue FromArray(IReadOnlyList<LogValue> items) =>
        new(LogValueKind.Array, items.ToImmutableArray());

    public static LogValue FromObject(IReadOnlyList<LogProperty>? properties) =>
        properties is null ? Null : new(LogValueKind.Object, properties.ToImmutableArray());

    public static LogValue FromObject(object? value) =>
        Normalize(value, depth: 0, new HashSet<object>(ReferenceEqualityComparer.Instance));

    public string ToDisplayString() => Kind switch
    {
        LogValueKind.Null => string.Empty,
        LogValueKind.Boolean => BooleanValue ? "True" : "False",
        LogValueKind.Integer => IntegerValue.ToString(CultureInfo.InvariantCulture),
        LogValueKind.Float => FloatValue.ToString(CultureInfo.InvariantCulture),
        LogValueKind.Decimal => DecimalValue.ToString(CultureInfo.InvariantCulture),
        LogValueKind.String => StringValue,
        LogValueKind.Array => $"[{ArrayValue.Count}]",
        LogValueKind.Object => $"{{{ObjectValue.Count}}}",
        _ => string.Empty
    };

    public override string ToString() => ToDisplayString();

    public void AppendSearchTerms(List<string> sink)
    {
        var budget = MaxSearchValues;
        AppendSearchTerms(sink, ref budget);
    }

    internal void AppendSearchTerms(List<string> sink, ref int budget)
    {
        if (budget <= 0)
        {
            return;
        }

        switch (Kind)
        {
            case LogValueKind.Null:
                return;
            case LogValueKind.Array:
                foreach (var item in ArrayValue)
                {
                    if (budget <= 0)
                    {
                        return;
                    }

                    item.AppendSearchTerms(sink, ref budget);
                }

                return;
            case LogValueKind.Object:
                foreach (var property in ObjectValue)
                {
                    if (budget <= 0)
                    {
                        return;
                    }

                    budget--;
                    sink.Add(property.Name);
                    property.Value.AppendSearchTerms(sink, ref budget);
                }

                return;
            default:
                budget--;
                sink.Add(ToDisplayString());
                return;
        }
    }

    private static LogValue Normalize(object? value, int depth, HashSet<object> activePath)
    {
        if (value is LogValue existing)
        {
            return existing;
        }

        if (value is null)
        {
            return Null;
        }

        switch (value)
        {
            case string text:
                return From(text);
            case bool boolean:
                return From(boolean);
            case byte number:
                return From((long)number);
            case sbyte number:
                return From((long)number);
            case short number:
                return From((long)number);
            case ushort number:
                return From((long)number);
            case int number:
                return From((long)number);
            case uint number:
                return From((long)number);
            case long number:
                return From(number);
            case ulong number:
                return number <= long.MaxValue ? From((long)number) : From(number.ToString(CultureInfo.InvariantCulture));
            case float number:
                return From((double)number);
            case double number:
                return From(number);
            case decimal number:
                return From(number);
            case DateTime dateTime:
                return From(dateTime.ToString("O", CultureInfo.InvariantCulture));
            case DateTimeOffset dateTimeOffset:
                return From(dateTimeOffset.ToString("O", CultureInfo.InvariantCulture));
            case char or Enum or Guid or Uri or TimeSpan:
                return From(value.ToString());
        }

        if (depth >= MaxDepth)
        {
            return From("[depth limit]");
        }

        if (!value.GetType().IsValueType && !activePath.Add(value))
        {
            return From("[cycle]");
        }

        try
        {
            return NormalizeContainer(value, depth + 1, activePath);
        }
        finally
        {
            if (!value.GetType().IsValueType)
            {
                activePath.Remove(value);
            }
        }
    }

    private static LogValue NormalizeContainer(object value, int nextDepth, HashSet<object> activePath)
    {
        switch (value)
        {
            case IEnumerable<LogProperty> typedProperties:
                return new(LogValueKind.Object, typedProperties.ToImmutableArray());

            case IReadOnlyDictionary<string, object?> readOnlyDictionary:
            {
                var properties = new List<LogProperty>(readOnlyDictionary.Count);
                foreach (var (key, item) in readOnlyDictionary)
                {
                    properties.Add(new LogProperty(key, Normalize(item, nextDepth, activePath)));
                }

                return FromObject(properties);
            }

            case IDictionary dictionary:
            {
                var properties = new List<LogProperty>(dictionary.Count);
                foreach (DictionaryEntry item in dictionary)
                {
                    properties.Add(new LogProperty(
                        item.Key?.ToString() ?? string.Empty,
                        Normalize(item.Value, nextDepth, activePath)));
                }

                return FromObject(properties);
            }

            case IEnumerable enumerable:
            {
                var items = new List<LogValue>();
                foreach (var item in enumerable)
                {
                    items.Add(Normalize(item, nextDepth, activePath));
                }

                return FromArray(items);
            }

            default:
                return From(value.ToString());
        }
    }
}
