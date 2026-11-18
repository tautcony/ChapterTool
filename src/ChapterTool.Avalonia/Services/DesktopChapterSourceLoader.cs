using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Core.Diagnostics;
using ChapterTool.Core.Importing;
using ChapterTool.Core.Session;

namespace ChapterTool.Avalonia.Services;

public sealed class DesktopChapterSourceLoader(IChapterLoadService loadService) : IChapterSourceLoader
{
    public ValueTask<ChapterImportResult> LoadAsync(
        ChapterSourceDocument source,
        IChapterImportProgressReporter? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);

        return source is LocalPathChapterSource localSource
            ? loadService.LoadAsync(localSource.NormalizedPath, progress, cancellationToken)
            : ValueTask.FromResult(ChapterImportResult.Failed(new ChapterDiagnostic(
                DiagnosticSeverity.Error,
                ChapterDiagnosticCode.UnsupportedInput,
                "The desktop host requires a local chapter source.")));
    }
}
