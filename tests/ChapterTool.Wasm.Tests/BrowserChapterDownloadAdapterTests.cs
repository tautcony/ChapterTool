using System.Runtime.Versioning;
using System.Text;
using ChapterTool.Avalonia.UI.Localization;
using ChapterTool.Core.Diagnostics;
using ChapterTool.Core.Editing;
using ChapterTool.Core.Exporting;
using ChapterTool.Core.Importing;
using ChapterTool.Core.Models;
using ChapterTool.Core.Transform;
using ChapterTool.Wasm.Services;

namespace ChapterTool.Wasm.Tests;

[SupportedOSPlatform("browser")]
public sealed class BrowserChapterDownloadAdapterTests
{
    private const string UnicodeText = "章🎬";

    [Fact]
    public async Task Typed_browser_download_port_passes_exact_filename_and_bytes()
    {
        var interop = new FakeBrowserInterop();
        var port = new JavaScriptBrowserDownloadPort(interop);
        byte[] expected = [0, 1, 0xFE, 0xFF];

        await port.StartDownloadAsync("chapters.bin", expected);

        Assert.Equal("chapters.bin", interop.DownloadFileName);
        Assert.Equal(expected, interop.DownloadContent);
        Assert.Equal(["downloadBytes"], interop.Calls);
    }

    [Theory]
    [InlineData(OutputTextEncoding.Utf8, true, "EFBBBFE7ABA0F09F8EAC")]
    [InlineData(OutputTextEncoding.Utf8, false, "E7ABA0F09F8EAC")]
    [InlineData(OutputTextEncoding.Utf16LittleEndian, true, "FFFE E07A3CD8ACDF")]
    [InlineData(OutputTextEncoding.Utf16LittleEndian, false, "E07A3CD8ACDF")]
    [InlineData(OutputTextEncoding.Utf16BigEndian, true, "FEFF 7AE0D83CDFAC")]
    [InlineData(OutputTextEncoding.Utf16BigEndian, false, "7AE0D83CDFAC")]
    [InlineData(OutputTextEncoding.Utf32LittleEndian, true, "FFFE0000 E07A0000ACF30100")]
    [InlineData(OutputTextEncoding.Utf32LittleEndian, false, "E07A0000ACF30100")]
    [InlineData(OutputTextEncoding.Utf32BigEndian, true, "0000FEFF 00007AE00001F3AC")]
    [InlineData(OutputTextEncoding.Utf32BigEndian, false, "00007AE00001F3AC")]
    public async Task Encodes_fixed_unicode_bytes_and_bom(
        OutputTextEncoding encoding,
        bool emitBom,
        string expectedHex)
    {
        var port = new RecordingDownloadPort();
        var adapter = new BrowserChapterDownloadAdapter(port);

        var handoff = await adapter.DownloadAsync("作品.txt", UnicodeText, encoding, emitBom);

        Assert.Equal("作品.txt", port.FileName);
        Assert.Equal(Convert.FromHexString(expectedHex.Replace(" ", string.Empty, StringComparison.Ordinal)), port.Content);
        Assert.Equal(new BrowserDownloadHandoff("作品.txt", port.Content!.Length, BrowserDownloadState.HandedToBrowser), handoff);
    }

    [Theory]
    [InlineData(ChapterExportFormat.Txt, "source.txt", "CHAPTER01=00:00:00.000\nCHAPTER01NAME=Intro\n")]
    [InlineData(ChapterExportFormat.Xml, "source.xml", XmlExpected)]
    [InlineData(ChapterExportFormat.Qpfile, "source.qpf", "0 I")]
    [InlineData(ChapterExportFormat.TimeCodes, "source.TimeCodes.txt", "00:00:00.000")]
    [InlineData(ChapterExportFormat.TsMuxerMeta, "source.TsMuxeR_Meta.txt", "--custom-\nchapters=00:00:00.000")]
    [InlineData(ChapterExportFormat.Cue, "source.cue", "REM Generate By ChapterTool\nTITLE \"Title\"\nFILE \"source.mkv\" WAVE\n  TRACK 01 AUDIO\n    TITLE \"Intro\"\n    INDEX 01 00:00:00\n")]
    [InlineData(ChapterExportFormat.Json, "source.json", "{\"sourceName\":null,\"chapter\":[{\"name\":\"Intro\",\"time\":0}]}")]
    [InlineData(ChapterExportFormat.WebVtt, "source.vtt", "WEBVTT\n\n00:00:00.000 --> 00:00:02.000\nIntro\n")]
    [InlineData(ChapterExportFormat.Celltimes, "source.txt", "0")]
    public async Task Serializes_every_format_to_fixed_download_bytes(
        ChapterExportFormat format,
        string expectedFileName,
        string expectedContent)
    {
        var chapterSet = new ChapterSet(
            "Title",
            "source.mkv",
            ChapterImportFormat.Ogm,
            FrameRateValue.Rational(24, 1),
            TimeSpan.FromSeconds(2),
            [new Chapter(1, TimeSpan.Zero, "Intro")]);
        var options = new ChapterSerializationOptions(
            format,
            XmlLanguage: "ja",
            SourceFileName: "source.mkv");
        var export = new ChapterContentService().Serialize(chapterSet, options);
        Assert.True(export.Success);
        Assert.Equal(expectedContent, export.Content);

        var port = new RecordingDownloadPort();
        var handoff = await new BrowserChapterDownloadAdapter(port).DownloadAsync(
            expectedFileName,
            export.Content,
            OutputTextEncoding.Utf8,
            emitBom: false);

        Assert.Equal(expectedFileName, port.FileName);
        Assert.Equal(Encoding.UTF8.GetBytes(expectedContent), port.Content);
        Assert.Equal(BrowserDownloadState.HandedToBrowser, handoff.State);
    }

    [Fact]
    public async Task Unicode_chapter_name_is_serialized_as_fixed_utf16_bom_bytes()
    {
        var chapterSet = new ChapterSet(
            "Title",
            "作品.txt",
            ChapterImportFormat.Ogm,
            FrameRateValue.Rational(24, 1),
            TimeSpan.FromSeconds(1),
            [new Chapter(1, TimeSpan.Zero, "章-日本")]);
        var export = new ChapterContentService().Serialize(
            chapterSet,
            new ChapterSerializationOptions(ChapterExportFormat.Txt));
        Assert.Equal("CHAPTER01=00:00:00.000\nCHAPTER01NAME=章-日本\n", export.Content);

        var port = new RecordingDownloadPort();
        await new BrowserChapterDownloadAdapter(port).DownloadAsync(
            "作品.txt",
            export.Content,
            OutputTextEncoding.Utf16LittleEndian,
            emitBom: true);

        Assert.Equal(
            "FFFE4300480041005000540045005200300031003D00300030003A00300030003A00300030002E003000300030000A004300480041005000540045005200300031004E0041004D0045003D00E07A2D00E5652C670A00",
            Convert.ToHexString(port.Content!));
    }

    [Fact]
    public async Task Browser_save_uses_shared_serialization_and_localized_success_diagnostic()
    {
        var port = new RecordingDownloadPort();
        var saveService = new BrowserChapterSaveService(
            new ChapterContentService(),
            new BrowserChapterDownloadAdapter(port));
        var chapterSet = new ChapterSet(
            "Title",
            "chapter-source.txt",
            ChapterImportFormat.Ogm,
            FrameRateValue.Rational(24, 1),
            TimeSpan.FromSeconds(12),
            [
                new Chapter(1, TimeSpan.FromSeconds(1), "Intro"),
                new Chapter(2, TimeSpan.FromSeconds(11), "Later")
            ]);

        var result = await saveService.SaveAsync(
            chapterSet,
            new ChapterSerializationOptions(
                ChapterExportFormat.Txt,
                TextEncoding: OutputTextEncoding.Utf16LittleEndian,
                EmitBom: true),
            directory: "ignored-directory",
            cancellationToken: CancellationToken.None,
            sourcePath: "chapter-source.txt");

        Assert.True(result.Success);
        Assert.Equal("chapter-source.txt", port.FileName);
        Assert.Equal(
            string.Join(Environment.NewLine,
            [
                "CHAPTER01=00:00:01.000",
                "CHAPTER01NAME=Intro",
                "CHAPTER02=00:00:11.000",
                "CHAPTER02NAME=Later",
                string.Empty
            ]),
            result.Content);
        Assert.Equal("FFFE", Convert.ToHexString(port.Content![..2]));
        Assert.Contains("The browser received the chapter download.", result.Diagnostics.Single().Message, StringComparison.Ordinal);

        var saved = Assert.Single(result.Diagnostics, static diagnostic => diagnostic.Code == ChapterDiagnosticCode.Saved);
        var localizer = new AppLocalizationManager("en-US");
        var localizedStatus = localizer.Format(
            $"Diagnostic.{saved.DisplayCode}",
            new Dictionary<string, object?>(StringComparer.Ordinal) { ["path"] = saved.Message });
        Assert.Equal("Saved: The browser received the chapter download.", localizedStatus);
    }

    private const string XmlExpected = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n"
        + "<!--<!DOCTYPE Tags SYSTEM \"matroskatags.dtd\">-->\n"
        + "<Chapters>\n"
        + "  <EditionEntry>\n"
        + "    <EditionFlagHidden>0</EditionFlagHidden>\n"
        + "    <EditionFlagDefault>0</EditionFlagDefault>\n"
        + "    <EditionUID>1809028700</EditionUID>\n"
        + "    <ChapterAtom>\n"
        + "      <ChapterDisplay>\n"
        + "        <ChapterString>Intro</ChapterString>\n"
        + "        <ChapterLanguage>ja</ChapterLanguage>\n"
        + "      </ChapterDisplay>\n"
        + "      <ChapterUID>1675259688</ChapterUID>\n"
        + "      <ChapterTimeStart>00:00:00.000000</ChapterTimeStart>\n"
        + "      <ChapterFlagHidden>0</ChapterFlagHidden>\n"
        + "      <ChapterFlagEnabled>1</ChapterFlagEnabled>\n"
        + "    </ChapterAtom>\n"
        + "  </EditionEntry>\n"
        + "</Chapters>";

    private sealed class RecordingDownloadPort : IBrowserDownloadPort
    {
        public string? FileName { get; private set; }

        public byte[]? Content { get; private set; }

        public ValueTask StartDownloadAsync(string fileName, byte[] content, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            FileName = fileName;
            Content = [.. content];
            return ValueTask.CompletedTask;
        }
    }
}
