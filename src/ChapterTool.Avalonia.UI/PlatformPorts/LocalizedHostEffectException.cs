namespace ChapterTool.Avalonia.UI.PlatformPorts;

/// <summary>Identifies a host-effect failure that has a localized user message.</summary>
public sealed class LocalizedHostEffectException(string resourceKey, Exception? innerException = null)
    : Exception(resourceKey, innerException)
{
    public string ResourceKey { get; } = string.IsNullOrWhiteSpace(resourceKey)
        ? throw new ArgumentException("A localization resource key is required.", nameof(resourceKey))
        : resourceKey;
}
