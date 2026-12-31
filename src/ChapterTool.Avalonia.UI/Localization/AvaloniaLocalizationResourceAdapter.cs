using Avalonia;

namespace ChapterTool.Avalonia.UI.Localization;

/// <summary>Applies shared localization values to Avalonia application resources.</summary>
public sealed class AvaloniaLocalizationResourceAdapter : IDisposable
{
    private readonly IAppLocalizer localizer;
    private readonly HashSet<string> appliedKeys = new(StringComparer.Ordinal);

    public AvaloniaLocalizationResourceAdapter(IAppLocalizer localizer)
    {
        this.localizer = localizer;
        localizer.CultureChanged += OnCultureChanged;
        Apply();
    }

    public void Dispose() => localizer.CultureChanged -= OnCultureChanged;

    private void OnCultureChanged(object? sender, EventArgs e) => Apply();

    private void Apply()
    {
        var application = Application.Current;
        if (application is null)
        {
            return;
        }

        var current = AppLocalizationResources.All.TryGetValue(localizer.CurrentCultureName, out var values)
            ? values
            : AppLocalizationResources.Fallback;
        var activeKeys = new HashSet<string>(AppLocalizationResources.Fallback.Keys, StringComparer.Ordinal);
        activeKeys.UnionWith(current.Keys);

        foreach (var key in appliedKeys.Where(key => !activeKeys.Contains(key)).ToArray())
        {
            application.Resources.Remove(key);
        }

        // Each resource write can invalidate the entire visual tree.
        foreach (var key in activeKeys)
        {
            var value = current.TryGetValue(key, out var translation) ? translation : AppLocalizationResources.Fallback[key];
            if (!application.Resources.TryGetValue(key, out var existing) || !Equals(existing, value))
            {
                application.Resources[key] = value;
            }
        }

        appliedKeys.Clear();
        appliedKeys.UnionWith(activeKeys);
    }
}
