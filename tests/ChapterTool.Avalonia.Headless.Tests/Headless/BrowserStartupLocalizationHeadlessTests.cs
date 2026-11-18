using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using ChapterTool.Avalonia.UI.Localization;
using ChapterTool.Avalonia.UI.ViewModels;
using ChapterTool.Avalonia.UI.Views.Tools;
using ChapterTool.Contracts.Configuration;

namespace ChapterTool.Avalonia.Headless.Tests.Headless;

[Collection(AvaloniaHeadlessTestCollection.Name)]
public sealed class BrowserStartupLocalizationHeadlessTests
{
    [AvaloniaFact]
    public async Task Opening_settings_after_browser_startup_keeps_the_shared_resources_in_English()
    {
        using var host = new MainWindowHeadlessTestHost(
            localizer: new AppLocalizationManager(),
            appSettings: new AppSettings(Language: "en-US"));

        Assert.Equal("常规", Application.Current!.Resources["Settings.General"]);

        host.Localizer.SetCulture("en-US");
        using var settings = new SettingsToolViewModel(
            host.ViewModel.ToolSession.Preferences,
            host.SettingsStore,
            host.Localizer,
            autoLoad: false);
        await settings.LoadAsync(TestContext.Current.CancellationToken);
        var window = await MainWindowHeadlessTestHost.RenderToolAsync(
            new SettingsToolView { DataContext = settings },
            settings);

        try
        {
            Assert.Equal("en-US", host.Localizer.CurrentCultureName);
            Assert.Equal("General", Application.Current.Resources["Settings.General"]);
            Assert.Equal("Appearance", Application.Current.Resources["Settings.Appearance"]);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(),
                static text => text.Text == "General");
        }
        finally
        {
            window.Close();
        }
    }
}
