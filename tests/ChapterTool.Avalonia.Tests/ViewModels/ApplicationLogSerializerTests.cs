using System.Text.Json;
using ChapterTool.Contracts.PlatformPorts;
using Microsoft.Extensions.Logging;

namespace ChapterTool.Avalonia.Tests.ViewModels;

public sealed class ApplicationLogSerializerTests
{
    [Fact]
    public void Writes_nonfinite_values_as_invariant_strings_and_finite_values_as_numbers()
    {
        var entry = new ApplicationLogEntry(
            DateTimeOffset.UnixEpoch,
            LogLevel.Information,
            "test",
            Properties:
            [
                new("nan", LogValue.From(double.NaN)),
                new("positive", LogValue.FromObject(float.PositiveInfinity)),
                new("negative", LogValue.FromObject(double.NegativeInfinity)),
                new("finite", LogValue.From(1.25))
            ]);

        using var batch = JsonDocument.Parse(ApplicationLogSerializer.FormatEntriesJson([entry]));
        var properties = batch.RootElement[0].GetProperty("properties");
        Assert.Equal("NaN", properties.GetProperty("nan").GetString());
        Assert.Equal("Infinity", properties.GetProperty("positive").GetString());
        Assert.Equal("-Infinity", properties.GetProperty("negative").GetString());
        Assert.Equal(1.25, properties.GetProperty("finite").GetDouble());
    }

    [Fact]
    public void Distinguishes_nulls_from_empty_objects_regardless_of_overload()
    {
        Assert.Same(LogValue.Null, LogValue.FromObject(null));
        Assert.Same(LogValue.Null, LogValue.FromObject((object?)null));
        var empty = LogValue.FromObject([]);
        Assert.Equal(LogValueKind.Object, empty.Kind);
        Assert.Empty(empty.ObjectValue);
    }

    [Fact]
    public void Replaces_cycles_with_a_marker_in_normalized_json()
    {
        var state = new Dictionary<string, object?>(StringComparer.Ordinal);
        state["self"] = state;
        var entry = new ApplicationLogEntry(
            DateTimeOffset.UnixEpoch,
            LogLevel.Information,
            "message",
            Properties: [new LogProperty("graph", LogValue.FromObject(state))]);

        using var document = JsonDocument.Parse(ApplicationLogSerializer.FormatEntryJson(entry));

        Assert.Equal("[cycle]", document.RootElement.GetProperty("properties").GetProperty("graph").GetProperty("self").GetString());
    }

    [Fact]
    public void Preserves_deterministic_metadata_and_unicode_text()
    {
        var entry = new ApplicationLogEntry(
            DateTimeOffset.UnixEpoch,
            LogLevel.Error,
            "章节 'quoted'",
            Category: "Test",
            Event: new EventId(7, "Diagnostic"),
            Detail: " detail ",
            Exception: " exception ",
            Properties: [new LogProperty("title", LogValue.From("章节"))]);

        var raw = ApplicationLogSerializer.FormatEntryJson(entry);

        Assert.Contains("章节 'quoted'", raw, StringComparison.Ordinal);
        Assert.Contains("+00:00", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("\\u7AE0", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\\u002B", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\\u0027", raw, StringComparison.OrdinalIgnoreCase);
        using var document = JsonDocument.Parse(raw);
        Assert.Equal("Test", document.RootElement.GetProperty("category").GetString());
        Assert.Equal(7, document.RootElement.GetProperty("eventId").GetInt32());
        Assert.Equal("Diagnostic", document.RootElement.GetProperty("eventName").GetString());
        Assert.Equal("detail", document.RootElement.GetProperty("detail").GetString());
        Assert.Equal("exception", document.RootElement.GetProperty("exception").GetString());
    }

    [Fact]
    public void Writes_indented_nested_values_and_preserves_explicit_nulls()
    {
        var entry = new ApplicationLogEntry(
            DateTimeOffset.UnixEpoch,
            LogLevel.Information,
            "message",
            Properties:
            [
                new LogProperty("explicitNull", LogValue.Null),
                new LogProperty("flag", LogValue.From(true)),
                new LogProperty("integer", LogValue.From(17)),
                new LogProperty("decimal", LogValue.From(2.5m)),
                new LogProperty("items", LogValue.FromArray([LogValue.From("章节"), LogValue.Null, LogValue.From(3)]))
            ]);

        var raw = ApplicationLogSerializer.FormatEntryJson(entry);

        Assert.Contains("\n  \"timestamp\"", raw, StringComparison.Ordinal);
        using var document = JsonDocument.Parse(raw);
        var root = document.RootElement;
        Assert.Equal(JsonValueKind.Null, root.GetProperty("category").ValueKind);
        var properties = root.GetProperty("properties");
        Assert.Equal(JsonValueKind.Null, properties.GetProperty("explicitNull").ValueKind);
        Assert.True(properties.GetProperty("flag").GetBoolean());
        Assert.Equal(17, properties.GetProperty("integer").GetInt32());
        Assert.Equal(2.5m, properties.GetProperty("decimal").GetDecimal());
        var items = properties.GetProperty("items");
        Assert.Equal("章节", items[0].GetString());
        Assert.Equal(JsonValueKind.Null, items[1].ValueKind);
        Assert.Equal(3, items[2].GetInt32());
    }

    [Fact]
    public void Replaces_values_beyond_the_depth_limit_with_a_marker()
    {
        object? nested = "terminal";
        for (var index = 0; index < 40; index++)
        {
            nested = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["next"] = nested
            };
        }

        var entry = new ApplicationLogEntry(
            DateTimeOffset.UnixEpoch,
            LogLevel.Information,
            "message",
            Properties: [new LogProperty("deep", LogValue.FromObject(nested))]);

        using var document = JsonDocument.Parse(ApplicationLogSerializer.FormatEntryJson(entry));
        var value = document.RootElement.GetProperty("properties").GetProperty("deep");
        while (value.ValueKind == JsonValueKind.Object)
        {
            value = value.GetProperty("next");
        }

        Assert.Equal("[depth limit]", value.GetString());
    }

    [Fact]
    public void Formats_display_strings_and_reports_scalar_kinds()
    {
        Assert.Equal(string.Empty, LogValue.Null.ToDisplayString());
        Assert.Equal("True", LogValue.True.ToString());
        Assert.Equal("False", LogValue.False.ToDisplayString());
        Assert.Equal("42", LogValue.From(42L).ToDisplayString());
        Assert.Equal("1.5", LogValue.From(1.5d).ToDisplayString());
        Assert.Equal("2.25", LogValue.From(2.25m).ToDisplayString());
        Assert.Equal("text", LogValue.From("text").ToDisplayString());

        var array = LogValue.FromArray([LogValue.From(1), LogValue.From(2)]);
        var obj = LogValue.FromObject([new LogProperty("k", LogValue.From("v"))]);
        Assert.False(array.IsScalar);
        Assert.False(obj.IsScalar);
        Assert.True(LogValue.From(1).IsScalar);
        Assert.Equal("[2]", array.ToDisplayString());
        Assert.Equal("{1}", obj.ToDisplayString());
    }

    [Fact]
    public void Normalizes_primitive_and_collection_runtime_values()
    {
        var list = new List<object?> { (byte)1, (sbyte)-2, (short)3, (ushort)4, 5, 6u, 7L, 8ul, ulong.MaxValue, 'x', TimeSpan.FromSeconds(5) };
        var hashtable = new System.Collections.Hashtable { ["key"] = DateTimeOffset.UnixEpoch };
        var wrapped = LogValue.FromObject(new Dictionary<string, object?>
        {
            ["list"] = list,
            ["table"] = hashtable,
            ["date"] = DateTime.UnixEpoch,
            ["existing"] = LogValue.True
        });

        Assert.Equal(LogValueKind.Object, wrapped.Kind);
        var props = wrapped.ObjectValue.ToDictionary(static p => p.Name, static p => p.Value, StringComparer.Ordinal);
        Assert.Equal(LogValueKind.Array, props["list"].Kind);
        Assert.Equal(LogValueKind.Integer, props["list"].ArrayValue[7].Kind);
        Assert.Equal(ulong.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture), props["list"].ArrayValue[8].StringValue);
        Assert.Equal(LogValueKind.Object, props["table"].Kind);
        Assert.Equal("1970-01-01T00:00:00.0000000+00:00", props["table"].ObjectValue[0].Value.StringValue);
        Assert.Same(LogValue.True, props["existing"]);
    }

    [Fact]
    public void Appends_search_terms_for_nested_values_and_stops_at_budget()
    {
        var terms = new List<string>();
        var obj = LogValue.FromObject([
            new LogProperty("empty", LogValue.Null),
            new LogProperty("items", LogValue.FromArray([LogValue.From("alpha"), LogValue.From(2)]))
        ]);

        obj.AppendSearchTerms(terms);

        Assert.Equal(["empty", "items", "alpha", "2"], terms);

        var capped = new List<string>();
        var largeArray = LogValue.FromArray(Enumerable.Range(0, 4200).Select(static i => LogValue.From(i)).ToArray());
        largeArray.AppendSearchTerms(capped);
        Assert.Equal(4096, capped.Count);
    }
}
