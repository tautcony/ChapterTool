using System.Runtime.Versioning;
using System.Text.Json;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Core.Boundaries;

namespace ChapterTool.Wasm.Services;

[SupportedOSPlatform("browser")]
public sealed class BrowserFileAccessAdapter : IBrowserFilePicker, IAsyncDisposable
{
    private readonly Guid ownerId = Guid.NewGuid();
    private readonly IBrowserInterop interop;
    private bool disposed;

    public BrowserFileAccessAdapter(IBrowserInterop? interop = null) => this.interop = interop ?? new BrowserInterop();

    public async ValueTask<BrowserFileHandle?> PickAsync(CancellationToken cancellationToken) =>
        await PickFileAsync(string.Empty, cancellationToken);

    public async ValueTask<BrowserFileHandle?> PickFileAsync(string accept, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(accept);
        ThrowIfDisposed();
        try
        {
            var json = await interop.PickFileAsync(accept, cancellationToken);
            return json is null ? null : CreateHandle(json);
        }
        catch (IOException exception)
        {
            throw new InvalidOperationException("The browser file picker failed.", exception);
        }
    }

    public async ValueTask<BrowserFileHandle?> FromDropAsync(object drop, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(drop);
        ThrowIfDisposed();
        if (drop is not IDataTransfer dataTransfer || !dataTransfer.Formats.Contains(DataFormat.File))
        {
            return null;
        }

        var file = dataTransfer.TryGetFiles()?.OfType<IStorageFile>().FirstOrDefault();
        if (file is null)
        {
            return null;
        }

        using (file)
        {
            await using var input = await file.OpenReadAsync();
            if (input.CanSeek && (input.Length <= 0 || !PortableInputPolicy.IsWithinLimit(input.Length)))
            {
                throw input.Length <= 0
                    ? new InvalidDataException("The selected file is empty.")
                    : new IOException("The selected file exceeds the browser input limit.");
            }

            using var output = new MemoryStream();
            var buffer = new byte[64 * 1024];
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var read = await input.ReadAsync(buffer, cancellationToken);
                if (read == 0)
                {
                    break;
                }

                if (output.Length + read > PortableInputPolicy.MaxBytes)
                {
                    throw new IOException("The selected file exceeds the browser input limit.");
                }

                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }

            if (output.Length == 0)
            {
                throw new InvalidDataException("The selected file is empty.");
            }

            var bytes = output.ToArray();
            return new BrowserFileHandle(file.Name, bytes.LongLength, new BrowserFileToken(ownerId, null, bytes));
        }
    }

    public BrowserFileHandle FromDropMetadata(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        ThrowIfDisposed();
        return CreateHandle(json);
    }

    public async ValueTask<byte[]> ReadAsync(BrowserFileHandle file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (file.NativeHandle is not BrowserFileToken token || token.OwnerId != ownerId)
        {
            throw new InvalidOperationException("The browser file handle belongs to another adapter.");
        }

        if (file.Length <= 0)
        {
            throw new InvalidDataException("The selected file is empty.");
        }

        if (!PortableInputPolicy.IsWithinLimit(file.Length))
        {
            throw new IOException("The selected file exceeds the browser input limit.");
        }

        if (token.BufferedBytes is { } bufferedBytes)
        {
            return bufferedBytes.ToArray();
        }

        try
        {
            var bytes = await interop.ReadFileBytesAsync(
                token.Id ?? throw new InvalidOperationException("The browser file token is invalid."),
                checked((int)PortableInputPolicy.MaxBytes),
                cancellationToken);
            if (bytes.Length == 0)
            {
                throw new InvalidDataException("The selected file is empty.");
            }

            if (!PortableInputPolicy.IsWithinLimit(bytes.LongLength))
            {
                throw new IOException("The selected file exceeds the browser input limit.");
            }

            return bytes;
        }
        catch (IOException exception)
        {
            throw new IOException("The browser could not read the selected file.", exception);
        }
    }

    public async ValueTask ReleaseAsync(BrowserFileHandle file, CancellationToken cancellationToken)
    {
        if (file.NativeHandle is not BrowserFileToken token || token.OwnerId != ownerId)
        {
            return;
        }

        if (token.BufferedBytes is { } bytes)
        {
            Array.Clear(bytes);
            return;
        }

        if (token.Id is null || disposed)
        {
            return;
        }

        try
        {
            await interop.ReleaseFileAsync(token.Id, cancellationToken);
        }
        catch (IOException)
        {
            // The browser page may have ended after the source bytes were copied.
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        try
        {
            await interop.ReleaseAllFilesAsync();
        }
        catch (IOException)
        {
            // Browser shutdown already released the JavaScript file references.
        }
    }

    private BrowserFileHandle CreateHandle(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var id = root.GetProperty("id").GetString();
        var name = root.GetProperty("name").GetString();
        var length = root.GetProperty("length").GetInt64();
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name) || length < 0)
        {
            throw new InvalidDataException("The browser returned invalid file metadata.");
        }

        return new BrowserFileHandle(name, length, new BrowserFileToken(ownerId, id, null));
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(disposed, this);

    private sealed record BrowserFileToken(Guid OwnerId, string? Id, byte[]? BufferedBytes);
}
