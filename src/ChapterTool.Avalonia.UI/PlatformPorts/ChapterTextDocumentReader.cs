using System.Text;

namespace ChapterTool.Avalonia.UI.PlatformPorts;

public static class ChapterTextDocumentReader
{
    public static string Decode(ChapterTextDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.Content.LongLength > ChapterTool.Core.Boundaries.PortableInputPolicy.MaxBytes)
        {
            throw new InvalidDataException("The selected template exceeds the input limit.");
        }

        using var stream = new MemoryStream(document.Content, writable: false);
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }
}
