using Autofac;
using Avalonia.Headless.XUnit;
using ChapterTool.Avalonia.Composition;
using ChapterTool.Avalonia.Headless.Tests.Headless;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Avalonia.UI.ViewModels;
using ChapterTool.Contracts.PlatformPorts;

namespace ChapterTool.Avalonia.Headless.Tests.Composition;

[Collection(AvaloniaHeadlessTestCollection.Name)]
public sealed class GuiCompositionIdentityHeadlessTests
{
    [AvaloniaFact]
    public void Desktop_host_resolves_one_window_view_model_and_composed_service_graph()
    {
        var settingsDirectory = Path.Combine(Path.GetTempPath(), $"ChapterTool.Tests.{Guid.NewGuid():N}");
        using var root = new AppCompositionRoot(settingsDirectory: settingsDirectory);

        var host = root.CreateHostComposition();
        var viewModel = root.CreateMainWindowViewModel();
        var window = root.ResolveMainWindow();

        Assert.Same(host, root.CreateHostComposition());
        Assert.Same(viewModel, root.CreateMainWindowViewModel());
        Assert.Same(viewModel, window.DataContext);
        Assert.Same(host.Workspace.SourceLoader, root.LifetimeScope.Resolve<IChapterSourceLoader>());
        Assert.Same(host.Workspace.SaveService, root.LifetimeScope.Resolve<IChapterSaveService>());
        Assert.Same(host.Effects.LogService, root.CreateApplicationLogService());
        Assert.Same(host.Settings.ThemeApplicationService, root.LifetimeScope.Resolve<IThemeApplicationService>());
        Assert.Same(host.Settings.FontFamilyCatalog, root.LifetimeScope.Resolve<IFontFamilyCatalog>());
        Assert.Same(host.Settings.FontApplicationService, root.LifetimeScope.Resolve<IFontApplicationService>());
        Assert.Same(host.AuxiliaryTools.Host, root.CreateAuxiliaryToolHost());
        Assert.Same(root.CreateToolCatalog(), root.LifetimeScope.Resolve<IToolCatalog>());
    }
}
