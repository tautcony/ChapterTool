using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Core.Boundaries;
using ChapterTool.Core.Diagnostics;
using ChapterTool.Core.Importing;
using ChapterTool.Core.Session;

namespace ChapterTool.Wasm.Services;

public sealed class BrowserChapterSourceLoader(ChapterContentService chapterService) : IChapterSourceLoader
{
    public async ValueTask<ChapterImportResult> LoadAsync(
        ChapterSourceDocument source,
        IChapterImportProgressReporter? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source is not BufferedChapterSource bufferedSource)
        {
            return ChapterImportResult.Failed(new ChapterDiagnostic(
                DiagnosticSeverity.Error,
                ChapterDiagnosticCode.UnsupportedInput,
                "The browser requires a buffered chapter source."));
        }

        if (bufferedSource.Content.Length == 0)
        {
            return ChapterImportResult.Failed(new ChapterDiagnostic(
                DiagnosticSeverity.Error,
                ChapterDiagnosticCode.InputEmpty,
                "The selected file is empty.",
                bufferedSource.FileName));
        }

        if (!PortableInputPolicy.IsWithinLimit(bufferedSource.Content.LongLength))
        {
            return ChapterImportResult.Failed(new ChapterDiagnostic(
                DiagnosticSeverity.Error,
                ChapterDiagnosticCode.InputTooLarge,
                "The selected file exceeds the browser input limit.",
                bufferedSource.FileName));
        }

        cancellationToken.ThrowIfCancellationRequested();
        return await chapterService.ImportAsync(bufferedSource.FileName, bufferedSource.Content, cancellationToken);
    }
}
