using System.Text.Json;
using System.Text.Json.Serialization;
using ChapterTool.Contracts.Shortcuts;

namespace ChapterTool.Contracts.Configuration;

/// <summary>Provides JSON metadata for reading and writing ChapterTool settings.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = false)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(FontSettings))]
[JsonSerializable(typeof(ThemeSettings))]
[JsonSerializable(typeof(ShortcutSettings))]
[JsonSerializable(typeof(ChapterToolSettings))]
public sealed partial class ChapterToolSettingsJsonSerializerContext : JsonSerializerContext;
