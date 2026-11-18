using System.Text.Json;
using ChapterTool.Avalonia.UI.ViewModels.Tools;
using ChapterTool.Contracts.PlatformPorts;
using Microsoft.Extensions.Logging;

namespace ChapterTool.Avalonia.Tests.ViewModels;

public sealed class LogRawValueFormatterTests
{
    [Fact]
    public void Replaces_cycles_with_a_marker_in_raw_json()
    {
        var state = new Dictionary<string, object?>(StringComparer.Ordinal);
        state["self"] = state;
        var entry = new ApplicationLogEntry(
            DateTimeOffset.UnixEpoch,
            LogLevel.Information,
            "message",
            StructuredState: state);

        using var document = JsonDocument.Parse(LogRawValueFormatter.Format(entry, "message"));

        Assert.Equal("[cycle]", document.RootElement.GetProperty("structuredState").GetProperty("self").GetString());
    }

    [Fact]
    public void Preserves_deterministic_metadata_and_unicode_text()
    {
        var entry = new ApplicationLogEntry(
            DateTimeOffset.UnixEpoch,
            LogLevel.Error,
            "message",
            Category: "Test",
            EventId: 7,
            EventName: "Diagnostic",
            TechnicalDetail: " detail ",
            ExceptionText: " exception ",
            StructuredState: new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["title"] = "章节"
            });

        var raw = LogRawValueFormatter.Format(entry, "章节");

        Assert.Contains("章节", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("\\u7AE0", raw, StringComparison.OrdinalIgnoreCase);
        using var document = JsonDocument.Parse(raw);
        Assert.Equal("Test", document.RootElement.GetProperty("category").GetString());
        Assert.Equal(7, document.RootElement.GetProperty("eventId").GetInt32());
        Assert.Equal("detail", document.RootElement.GetProperty("technicalDetail").GetString());
    }

    [Fact]
    public void Writes_indented_nested_values_and_preserves_explicit_nulls()
    {
        var entry = new ApplicationLogEntry(
            DateTimeOffset.UnixEpoch,
            LogLevel.Information,
            "message",
            StructuredState: new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["explicitNull"] = null,
                ["flag"] = true,
                ["integer"] = 17,
                ["decimal"] = 2.5m,
                ["items"] = new object?[] { "章节", null, 3 }
            });

        var raw = LogRawValueFormatter.Format(entry, "message");

        Assert.Contains("\n  \"timestamp\"", raw, StringComparison.Ordinal);
        using var document = JsonDocument.Parse(raw);
        var root = document.RootElement;
        Assert.Equal(JsonValueKind.Null, root.GetProperty("operation").ValueKind);
        Assert.Equal(JsonValueKind.Null, root.GetProperty("category").ValueKind);
        var structuredState = root.GetProperty("structuredState");
        Assert.Equal(JsonValueKind.Null, structuredState.GetProperty("explicitNull").ValueKind);
        Assert.True(structuredState.GetProperty("flag").GetBoolean());
        Assert.Equal(17, structuredState.GetProperty("integer").GetInt32());
        Assert.Equal(2.5m, structuredState.GetProperty("decimal").GetDecimal());
        var items = structuredState.GetProperty("items");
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
            StructuredState: new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["deep"] = nested
            });

        using var document = JsonDocument.Parse(LogRawValueFormatter.Format(entry, "message"));
        var value = document.RootElement.GetProperty("structuredState").GetProperty("deep");
        while (value.ValueKind == JsonValueKind.Object)
        {
            value = value.GetProperty("next");
        }

        Assert.Equal("[depth limit]", value.GetString());
    }
}
