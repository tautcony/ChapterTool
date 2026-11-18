using System.Text.Json.Serialization;
using ChapterTool.Infrastructure.Importing.Media;

namespace ChapterTool.Infrastructure.Configuration;

/// <summary>Provides source-generated JSON metadata for ffprobe output.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true)]
[JsonSerializable(typeof(FfprobeChapterOutput))]
internal sealed partial class FfprobeJsonSerializerContext : JsonSerializerContext;
