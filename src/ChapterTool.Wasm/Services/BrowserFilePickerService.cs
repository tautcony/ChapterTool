using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Core.Boundaries;
using ChapterTool.Core.Session;

namespace ChapterTool.Wasm.Services;

public sealed class BrowserFilePickerService(
    IBrowserFilePicker fileAccess,
    BrowserChapterSourcePicker sourcePicker,
    Action<string, IReadOnlyList<ChapterTool.Core.Diagnostics.ChapterDiagnostic>>? reportReadFailure = null) : IFilePickerService
{
    public ValueTask<string?> PickSourceAsync(CancellationToken cancellationToken) =>
        ValueTask.FromException<string?>(new NotSupportedException(
            "Browser source selection returns a buffered ChapterSourceDocument, not a local path."));

    public ValueTask<string?> PickMplsAsync(CancellationToken cancellationToken) =>
        ValueTask.FromException<string?>(new NotSupportedException(
            "Browser source selection returns a buffered ChapterSourceDocument, not a local path."));

    public ValueTask<ChapterTextDocument?> PickChapterNameTemplateAsync(CancellationToken cancellationToken) =>
        PickTextDocumentAsync(".txt,text/plain", cancellationToken);

    public ValueTask<ChapterTextDocument?> PickLuaExpressionScriptAsync(CancellationToken cancellationToken) =>
        PickTextDocumentAsync(".lua,text/plain", cancellationToken);

    public async ValueTask<ChapterSourceDocument?> PickSourceDocumentAsync(CancellationToken cancellationToken)
    {
        var result = await sourcePicker.PickSourceResultAsync(cancellationToken);
        if (!result.Success)
        {
            reportReadFailure?.Invoke("Load", result.Diagnostics);
        }

        return result.Source;
    }

    public async ValueTask<ChapterSourceDocument?> PickMplsDocumentAsync(CancellationToken cancellationToken)
    {
        var file = await fileAccess.PickFileAsync(".mpls", cancellationToken);
        var result = await sourcePicker.ReadSourceAsync(
            () => ValueTask.FromResult(file),
            cancellationToken);
        if (!result.Success)
        {
            reportReadFailure?.Invoke("Append MPLS", result.Diagnostics);
        }

        return result.Success ? result.Source : null;
    }

    public async ValueTask<ChapterSourceDocument?> ConvertDropAsync(object drop, CancellationToken cancellationToken)
    {
        var result = await sourcePicker.FromDropResultAsync(drop, cancellationToken);
        if (!result.Success)
        {
            reportReadFailure?.Invoke("Load", result.Diagnostics);
        }

        return result.Source;
    }

    private async ValueTask<ChapterTextDocument?> PickTextDocumentAsync(
        string accept,
        CancellationToken cancellationToken)
    {
        var file = await fileAccess.PickFileAsync(accept, cancellationToken);
        if (file is null)
        {
            return null;
        }

        try
        {
            if (file.Length <= 0)
            {
                throw new InvalidDataException("The selected text file is empty.");
            }

            if (!PortableInputPolicy.IsWithinLimit(file.Length))
            {
                throw new IOException("The selected text file exceeds the browser input limit.");
            }

            var content = await fileAccess.ReadAsync(file, cancellationToken);
            if (content.Length == 0)
            {
                throw new InvalidDataException("The selected text file is empty.");
            }

            if (!PortableInputPolicy.IsWithinLimit(content.LongLength))
            {
                throw new IOException("The selected text file exceeds the browser input limit.");
            }

            return new ChapterTextDocument(file.Name, content);
        }
        finally
        {
            await fileAccess.ReleaseAsync(file, CancellationToken.None);
        }
    }
}
