using System.Runtime.Versioning;
using System.Text;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Core.Boundaries;
using ChapterTool.Core.Diagnostics;
using ChapterTool.Core.Importing;
using ChapterTool.Core.Session;
using ChapterTool.Wasm.Services;

namespace ChapterTool.Wasm.Tests;

[SupportedOSPlatform("browser")]
public sealed class BrowserSourceAdapterTests
{
    [Fact]
    public async Task PickerRejectsOverLimitBeforeAndAfterReadAndReleasesEachHandle()
    {
        var access = new FakeBrowserFilePicker
        {
            Picked = new BrowserFileHandle("too-large.txt", PortableInputPolicy.MaxBytes + 1, new object()),
        };
        var picker = new BrowserChapterSourcePicker(access);

        var beforeRead = await picker.PickSourceResultAsync(CancellationToken.None);

        Assert.False(beforeRead.Success);
        Assert.Equal(ChapterDiagnosticCode.InputTooLarge, beforeRead.Diagnostics.Single().Code);
        Assert.Equal(0, access.ReadCount);
        Assert.Equal(1, access.ReleaseCount);

        access.Picked = new BrowserFileHandle("growing.txt", PortableInputPolicy.MaxBytes, new object());
        access.Bytes = new byte[checked((int)PortableInputPolicy.MaxBytes + 1)];

        var afterRead = await picker.PickSourceResultAsync(CancellationToken.None);

        Assert.False(afterRead.Success);
        Assert.Equal(ChapterDiagnosticCode.InputTooLarge, afterRead.Diagnostics.Single().Code);
        Assert.Equal(1, access.ReadCount);
        Assert.Equal(2, access.ReleaseCount);
    }

    [Fact]
    public async Task PickerReportsEmptyAndDeniedReadsButPropagatesCancellation()
    {
        var access = new FakeBrowserFilePicker
        {
            Picked = new BrowserFileHandle("empty.txt", 0, new object()),
        };
        var picker = new BrowserChapterSourcePicker(access);

        var declaredEmpty = await picker.PickSourceResultAsync(CancellationToken.None);
        Assert.Equal(ChapterDiagnosticCode.InputEmpty, declaredEmpty.Diagnostics.Single().Code);
        Assert.Equal(0, access.ReadCount);

        access.Picked = new BrowserFileHandle("empty-after-read.txt", 5, new object());
        access.Bytes = [];
        var actualEmpty = await picker.PickSourceResultAsync(CancellationToken.None);
        Assert.Equal(ChapterDiagnosticCode.InputEmpty, actualEmpty.Diagnostics.Single().Code);

        access.ReadException = new UnauthorizedAccessException("denied");
        var denied = await picker.PickSourceResultAsync(CancellationToken.None);
        Assert.Equal(ChapterDiagnosticCode.InputReadFailed, denied.Diagnostics.Single().Code);

        access.ReadException = new OperationCanceledException();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await picker.PickSourceResultAsync(CancellationToken.None));

        access.ReadException = null;
        access.Picked = null;
        var canceledPicker = await picker.PickSourceResultAsync(CancellationToken.None);
        Assert.Null(canceledPicker.Source);
        Assert.Empty(canceledPicker.Diagnostics);

        access.PickException = new UnauthorizedAccessException("picker denied");
        var deniedPicker = await picker.PickSourceResultAsync(CancellationToken.None);
        Assert.Equal(ChapterDiagnosticCode.InputReadFailed, deniedPicker.Diagnostics.Single().Code);
        access.PickException = new OperationCanceledException();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await picker.PickSourceResultAsync(CancellationToken.None));
    }

    [Fact]
    public async Task BufferedSourceRetainsBytesAndBrowserLoaderUsesPortableCoreImport()
    {
        var expected = "CHAPTER01=00:00:00.000\nCHAPTER01NAME=Opening\n"u8.ToArray();
        var access = new FakeBrowserFilePicker
        {
            Picked = new BrowserFileHandle("chapters.txt", expected.Length, new object()),
            Bytes = expected,
        };
        var picker = new BrowserChapterSourcePicker(access);

        var read = await picker.PickSourceResultAsync(CancellationToken.None);
        var source = Assert.IsType<BufferedChapterSource>(read.Source);
        Assert.Same(expected, source.Content);
        Assert.Equal(1, access.ReleaseCount);

        var loader = new BrowserChapterSourceLoader(new ChapterContentService());
        var result = await loader.LoadAsync(source, progress: null, CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal("Opening", result.Groups[0].Entries[0].ChapterSet.Chapters[0].Name);
        Assert.True(source.Content.SequenceEqual(expected));

        var unsupported = await loader.LoadAsync(
            new LocalPathChapterSource("chapters.txt"),
            progress: null,
            CancellationToken.None);
        Assert.False(unsupported.Success);
        Assert.Equal(ChapterDiagnosticCode.UnsupportedInput, unsupported.Diagnostics.Single().Code);
    }

    [Fact]
    public async Task TextPickerReturnsBoundedTemplateAndLuaBytesForSharedDecoder()
    {
        byte[] templateBytes = [0xEF, 0xBB, 0xBF, .. "First\nSecond"u8.ToArray()];
        var luaBytes = Encoding.UTF8.GetBytes("-- Unicode: Chapter\nreturn t + 1");
        var access = new FakeBrowserFilePicker();
        access.PickQueue.Enqueue(new BrowserFileHandle("names.txt", templateBytes.Length, new object()));
        access.BytesQueue.Enqueue(templateBytes);
        access.PickQueue.Enqueue(new BrowserFileHandle("expression.lua", luaBytes.Length, new object()));
        access.BytesQueue.Enqueue(luaBytes);
        var textPicker = new BrowserFilePickerService(access, new BrowserChapterSourcePicker(access));

        var template = Assert.IsType<ChapterTextDocument>(await textPicker.PickChapterNameTemplateAsync(CancellationToken.None));
        var script = Assert.IsType<ChapterTextDocument>(await textPicker.PickLuaExpressionScriptAsync(CancellationToken.None));

        Assert.Equal("First\nSecond", ChapterTextDocumentReader.Decode(template));
        Assert.Equal("-- Unicode: Chapter\nreturn t + 1", ChapterTextDocumentReader.Decode(script));
        Assert.Throws<DecoderFallbackException>(() =>
            ChapterTextDocumentReader.Decode(new ChapterTextDocument("invalid.txt", [0xFF, 0xFF])));
        Assert.Equal(".txt,text/plain", access.AcceptQueue[0]);
        Assert.Equal(".lua,text/plain", access.AcceptQueue[1]);
        Assert.Equal(2, access.ReleaseCount);
    }

    [Fact]
    public async Task BrowserFileInteropUsesTypedBytesAndReleasesOpaqueFileHandles()
    {
        var expected = new byte[] { 0, 0xEF, 0xBB, 0xBF, 0xFF };
        var interop = new FakeBrowserInterop
        {
            PickedFileJson = """{"id":"file-1","name":"sample.txt","length":5}""",
            FileBytes = expected,
        };
        var access = new BrowserFileAccessAdapter(interop);

        var file = Assert.IsType<BrowserFileHandle>(await access.PickFileAsync(".txt,text/plain", CancellationToken.None));
        var bytes = await access.ReadAsync(file, CancellationToken.None);
        await access.ReleaseAsync(file, CancellationToken.None);

        Assert.Equal(expected, bytes);
        Assert.Equal(".txt,text/plain", interop.LastPickedAccept);
        Assert.Equal("file-1", interop.LastReadFileId);
        Assert.Equal(PortableInputPolicy.MaxBytes, interop.LastReadLimit);
        Assert.Equal(["pickFile", "readFileBytes", "releaseFile"], interop.Calls);
        Assert.Equal(["file-1"], interop.FileIdsReleased);
        await access.DisposeAsync();
        Assert.Equal(["pickFile", "readFileBytes", "releaseFile", "releaseAllFiles"], interop.Calls);
    }

    [Fact]
    public async Task TextPickerDoesNotInventLocalPathsAndRejectsOverLimitBytes()
    {
        var access = new FakeBrowserFilePicker
        {
            Picked = new BrowserFileHandle("too-large.lua", PortableInputPolicy.MaxBytes + 1, new object()),
        };
        var picker = new BrowserFilePickerService(access, new BrowserChapterSourcePicker(access));

        await Assert.ThrowsAsync<IOException>(async () =>
            await picker.PickLuaExpressionScriptAsync(CancellationToken.None));
        await Assert.ThrowsAsync<NotSupportedException>(async () =>
            await picker.PickSourceAsync(CancellationToken.None));
        Assert.Equal(0, access.ReadCount);
        Assert.Equal(1, access.ReleaseCount);
    }

    private sealed class FakeBrowserFilePicker : IBrowserFilePicker
    {
        public BrowserFileHandle? Picked { get; set; }

        public byte[] Bytes { get; set; } = [];

        public Exception? ReadException { get; set; }

        public Exception? PickException { get; set; }

        public int ReadCount { get; private set; }

        public int ReleaseCount { get; private set; }

        public Queue<BrowserFileHandle?> PickQueue { get; } = new();

        public Queue<byte[]> BytesQueue { get; } = new();

        public List<string> AcceptQueue { get; } = [];

        public ValueTask<BrowserFileHandle?> PickAsync(CancellationToken cancellationToken) =>
            PickAsyncCore();

        private ValueTask<BrowserFileHandle?> PickAsyncCore()
        {
            if (PickException is not null)
            {
                return ValueTask.FromException<BrowserFileHandle?>(PickException);
            }

            return ValueTask.FromResult(Picked);
        }

        public ValueTask<BrowserFileHandle?> PickFileAsync(string accept, CancellationToken cancellationToken)
        {
            AcceptQueue.Add(accept);
            return ValueTask.FromResult(PickQueue.Count == 0 ? Picked : PickQueue.Dequeue());
        }

        public ValueTask<BrowserFileHandle?> FromDropAsync(object drop, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Picked);

        public ValueTask<byte[]> ReadAsync(BrowserFileHandle file, CancellationToken cancellationToken)
        {
            ReadCount++;
            if (ReadException is not null)
            {
                return ValueTask.FromException<byte[]>(ReadException);
            }

            return ValueTask.FromResult(BytesQueue.Count == 0 ? Bytes : BytesQueue.Dequeue());
        }

        public ValueTask ReleaseAsync(BrowserFileHandle file, CancellationToken cancellationToken)
        {
            ReleaseCount++;
            return ValueTask.CompletedTask;
        }
    }

}
