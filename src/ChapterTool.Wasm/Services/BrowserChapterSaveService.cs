using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Core.Diagnostics;
using ChapterTool.Core.Exporting;
using ChapterTool.Core.Importing;
using ChapterTool.Core.Models;

namespace ChapterTool.Wasm.Services;

public sealed class BrowserChapterSaveService(
    ChapterContentService contentService,
    BrowserChapterDownloadAdapter downloadAdapter) : IChapterSaveService
{
    public async ValueTask<ChapterExportResult> SaveAsync(
        ChapterSet info,
        ChapterSerializationOptions options,
        string? directory,
        CancellationToken cancellationToken,
        string? sourcePath = null)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(options);
        var result = contentService.Serialize(info, options);
        if (!result.Success)
        {
            return result;
        }

        try
        {
            var baseName = ChapterSavePath.BuildBaseFileName(info, sourcePath);
            await downloadAdapter.DownloadAsync(
                baseName + result.FileExtension,
                result.Content,
                options.TextEncoding,
                options.EmitBom,
                cancellationToken);
            return result with
            {
                Diagnostics =
                [
                    .. result.Diagnostics,
                    new ChapterDiagnostic(
                        DiagnosticSeverity.Info,
                        ChapterDiagnosticCode.Saved,
                        "The browser received the chapter download.")
                ]
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            return result with
            {
                Success = false,
                Diagnostics =
                [
                    .. result.Diagnostics,
                    new ChapterDiagnostic(
                        DiagnosticSeverity.Error,
                        ChapterDiagnosticCode.SaveFailed,
                        $"The browser could not start the chapter download: {exception.Message}",
                        Arguments: new Dictionary<string, object?>(StringComparer.Ordinal) { ["message"] = exception.Message })
                ]
            };
        }
    }
}
