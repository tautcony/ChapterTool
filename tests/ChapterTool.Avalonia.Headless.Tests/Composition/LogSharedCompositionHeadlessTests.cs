using Autofac;
using Avalonia.Headless.XUnit;
using ChapterTool.Avalonia.Composition;
using ChapterTool.Avalonia.Headless.Tests.Headless;
using Microsoft.Extensions.Logging;

namespace ChapterTool.Avalonia.Headless.Tests.Composition;

[Collection(AvaloniaHeadlessTestCollection.Name)]
public sealed class LogSharedCompositionHeadlessTests
{
    [AvaloniaFact]
    public void Desktop_composition_uses_one_shared_log_capture_for_service_and_logger_provider()
    {
        var settingsDirectory = Path.Combine(Path.GetTempPath(), $"ChapterTool.Tests.{Guid.NewGuid():N}");
        using var composition = new AppCompositionRoot(settingsDirectory: settingsDirectory);
        var logService = composition.CreateApplicationLogService();
        var loggerProvider = composition.LifetimeScope.Resolve<ILoggerProvider>();

        Assert.Same(logService, loggerProvider);

        loggerProvider.CreateLogger("Shared.Log.Identity").LogWarning("Captured once");

        var entry = Assert.Single(logService.Entries);
        Assert.Equal("Shared.Log.Identity", entry.Category);
        Assert.Equal("Captured once", entry.Message);
    }
}
