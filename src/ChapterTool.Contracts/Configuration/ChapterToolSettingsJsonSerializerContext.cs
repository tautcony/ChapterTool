using System.Text.Json;
using System.Text.Json.Serialization;
using ChapterTool.Contracts.Shortcuts;

namespace ChapterTool.Contracts.Configuration;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = false)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(FontSettings))]
[JsonSerializable(typeof(ThemeSettings))]
[JsonSerializable(typeof(ShortcutSettings))]
[JsonSerializable(typeof(ChapterToolSettings))]
public sealed partial class ChapterToolSettingsJsonSerializerContext : JsonSerializerContext;
