using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace ChapterTool.Wasm.Services;

/// <summary>Passes files dropped in the browser to the chapter import workflow.</summary>
[SupportedOSPlatform("browser")]
public static partial class BrowserFileDropBridge
{
    private static Func<string, Task<bool>>? receiveFile;

    internal static void SetReceiver(Func<string, Task<bool>>? receiver) => receiveFile = receiver;

    [JSExport]
    public static Task<bool> ReceiveDroppedFileAsync(string fileJson) =>
        receiveFile?.Invoke(fileJson) ?? Task.FromResult(false);
}
