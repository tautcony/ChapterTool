using Avalonia.Headless.XUnit;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Avalonia.UI.ViewModels.Tools;

namespace ChapterTool.Avalonia.Headless.Tests.Headless;

[Collection(AvaloniaHeadlessTestCollection.Name)]
public sealed class StandardToolCatalogHeadlessTests
{
    [AvaloniaFact]
    public async Task StandardCatalogHistoryViewRoutesCloseThroughTheSuppliedCallback()
    {
        using var host = new MainWindowHeadlessTestHost();
        await host.LoadAsync("movie.txt");
        var catalog = StandardToolCatalogFactory.Create();
        Assert.True(catalog.TryGet(ToolIds.History, out var history));
        var closeCount = 0;
        var context = new ToolCreationContext(
            host.ViewModel.ToolSession,
            host.Localizer,
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            string.Empty,
            null!,
            null!,
            CloseTool: () => closeCount++);

        var content = history.CreateContent(context);
        var historyViewModel = Assert.IsType<HistoryToolViewModel>(content.DataContext);
        await historyViewModel.CloseCommand.ExecuteAsync();

        Assert.Equal(1, closeCount);
        historyViewModel.Dispose();
    }
}
