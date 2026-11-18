using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Core.Boundaries;

namespace ChapterTool.Avalonia.Services;

public static class DesktopTextDocumentReader
{
    public static async ValueTask<ChapterTextDocument> ReadAsync(
        string path,
        CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        var copy = await PortableInputPolicy.CopyToBoundedMemoryAsync(stream, cancellationToken);
        if (copy.Exceeded)
        {
            throw new InvalidDataException("The selected file exceeds the input limit.");
        }

        await using var content = copy.Stream!;
        return new ChapterTextDocument(Path.GetFileName(path), content.ToArray());
    }
}
