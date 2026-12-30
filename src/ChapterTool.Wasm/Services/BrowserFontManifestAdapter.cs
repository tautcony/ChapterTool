using System.Runtime.Versioning;
using System.Text.Json;

namespace ChapterTool.Wasm.Services;

[SupportedOSPlatform("browser")]
public sealed class BrowserFontManifestAdapter
{
    private readonly IBrowserInterop interop;

    public BrowserFontManifestAdapter(IBrowserInterop? interop = null) => this.interop = interop ?? new BrowserInterop();

    public async ValueTask<IReadOnlyList<BrowserFontDescriptor>> ReadAsync(
        CancellationToken cancellationToken = default)
    {
        var json = await interop.GetReleaseFontDescriptorsAsync(cancellationToken);
        return JsonSerializer.Deserialize(
                json,
                BrowserFontManifestJsonSerializerContext.Default.BrowserFontDescriptorArray)
            ?? throw new InvalidDataException("The browser font manifest contains no descriptors.");
    }
}

public sealed record BrowserFontDescriptor(
    string Role,
    string Family,
    string Style,
    int Weight,
    string Format,
    string Url);

/// <summary>Provides JSON metadata for reading the browser font manifest.</summary>
[System.Text.Json.Serialization.JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[System.Text.Json.Serialization.JsonSerializable(typeof(BrowserFontDescriptor[]))]
internal sealed partial class BrowserFontManifestJsonSerializerContext : System.Text.Json.Serialization.JsonSerializerContext;
