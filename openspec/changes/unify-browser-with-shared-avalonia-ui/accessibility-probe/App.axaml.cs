using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ChapterTool.Avalonia.UI.Localization;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Avalonia.UI.PlatformPorts.SessionPorts;
using ChapterTool.Avalonia.UI.ViewModels;
using ChapterTool.Avalonia.UI.ViewModels.Tools;
using ChapterTool.Avalonia.UI.Views.Controls;
using ChapterTool.Contracts.Configuration;
using ChapterTool.Contracts.PlatformPorts;
using ChapterTool.Core.Editing;
using ChapterTool.Core.Exporting;
using ChapterTool.Core.Importing;
using ChapterTool.Core.Models;
using ChapterTool.Core.Session;
using ChapterTool.Core.Transform;
using ChapterTool.Core.Transform.Expressions;
using ChapterTool.Core.Transform.Expressions.Lua;
using Microsoft.Extensions.Logging;
using System.ComponentModel;
using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json;

namespace Probe;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        TextToolTrimProbe.Verify();
        SettingsTrimProbe.Verify();
        var formatter = new ChapterTimeFormatter();
        var exporter = new ChapterExportService(formatter);
        var localizer = new AppLocalizationManager("en-US");
        _ = new AvaloniaLocalizationResourceAdapter(localizer);
        var settings = new BrowserSettings();
        var fonts = new BrowserFonts();
        var theme = new AvaloniaThemeApplicationService();
        var fontService = new AvaloniaFontApplicationService(fonts);
        var expression = new LuaExpressionScriptService();
        var authoring = new ExpressionAuthoringService(expression);
        var logs = new ApplicationLogPanelProvider();
        var files = new ProbeFiles();
        files.Seed("frame-probe.txt", Encoding.UTF8.GetBytes(
            "CHAPTER01=00:00:00.520940\nCHAPTER01NAME=Frame probe\n" +
            "CHAPTER02=00:00:01.520940\nCHAPTER02NAME=Second chapter\n"));
        var presenter = new EmbeddedToolPresenter();
        var capabilities = new RuntimeCapabilities(RuntimeSourceMode.BufferedPortable, RuntimeOutputMode.BrowserDownload,
            RuntimeSecondarySurfaceMode.InView, false, false, false, false, false);
        var tools = new EmbeddedAuxiliaryToolHost(StandardToolCatalogFactory.Create(), presenter, request =>
            new ToolCreationContext(request.Session, localizer, settings, theme,
                new UnavailableSettingsPickerService(), new UnavailableExternalToolLocator(), new UnavailableShellService(),
                fonts, fontService, "", authoring, new UnavailableClipboardService(), FilePicker: files,
                Capabilities: capabilities, CloseTool: request.CloseTool));
        var vm = new MainWindowViewModel(files, new BrowserSave(exporter), new ChapterEditingService(formatter),
            new ChapterSegmentService(), tools, formatter, logs, new ProbeLogger(),
            new FrameRateService(), localizer, expression, exporter, new UnavailableShellService(), settings,
            authoring, capabilities);
        var view = new ChapterTool.Avalonia.UI.Views.MainView(vm, _ => files, presenter);
        view.AttachedToVisualTree += async (_, _) => { await view.InitializeAsync();
            await vm.LoadCommand.ExecuteAsync(new LocalPathChapterSource("frame-probe.txt"));
            Dispatcher.UIThread.Post(async () =>
            {
                try
                {
                    await FramePresentationTrimProbe.VerifyAsync(view, vm);
                    foreach (var control in view.GetVisualDescendants().OfType<Control>())
                    {
                        if (control.Name is not ("LoadButton" or "SettingsButton" or "ChapterGrid")) continue;
                        var peer = ControlAutomationPeer.CreatePeerForElement(control);
                        Console.WriteLine($"[a11y-peer] {control.Name}|{peer?.GetAutomationControlType()}|{peer?.GetName()}|{peer?.GetAutomationId()}");
                    }
                    Bridge.Ready();
                }
                catch (Exception exception)
                {
                    Console.WriteLine($"[frame-trim-probe] failed: {exception}");
                    throw;
                }
            }, DispatcherPriority.Background); };
        if (ApplicationLifetime is ISingleViewApplicationLifetime single) single.MainView = view;
        base.OnFrameworkInitializationCompleted();
    }
}

internal static class FramePresentationTrimProbe
{
    public static async Task VerifyAsync(
        ChapterTool.Avalonia.UI.Views.MainView view,
        MainWindowViewModel viewModel)
    {
        var grid = view.FindControl<DataGrid>("ChapterGrid")
            ?? throw new InvalidOperationException("Frame trimmed probe could not find ChapterGrid.");
        var framesColumn = grid.Columns.Single(column =>
            column.Tag?.ToString() == ChapterGridColumnIds.Frames);
        var row = viewModel.Rows[0];
        grid.SelectedItem = row;
        grid.CurrentColumn = framesColumn;
        grid.ScrollIntoView(row, framesColumn);
        grid.UpdateLayout();

        var frameViews = grid.GetVisualDescendants().OfType<FramePresentationView>().ToArray();
        var normalViews = frameViews
            .Where(control => control.IsEffectivelyVisible
                && !control.Classes.Contains("framePreview")
                && control.GetVisualAncestors().OfType<DataGridCell>()
                    .Any(cell => ReferenceEquals(cell.DataContext, row))
                && Equals(control.Presentation, row.FramePresentation))
            .ToArray();
        Require(normalViews.Length == 1,
            $"normal frame view count={normalViews.Length}; row={row.FramePresentation?.PlainNumericText}; " +
            $"gridRows={grid.GetVisualDescendants().OfType<DataGridRow>().Count()}, " +
            $"gridBounds={grid.Bounds}, views=[{string.Join("; ", frameViews.Select(DescribeFrameView))}]");
        var normalView = normalViews[0];
        RequireFrameText(normalView, row.FramePresentation, "normal frame display");

        Require(grid.BeginEdit(), "frame editor could not enter edit mode");
        grid.UpdateLayout();
        var editors = grid.GetVisualDescendants().OfType<TextBox>()
            .Where(control => control.Classes.Contains("gridEditor"))
            .ToArray();
        Require(editors.Length == 1,
            $"frame editor count={editors.Length}; text boxes=[{string.Join("; ",
                grid.GetVisualDescendants().OfType<TextBox>().Select(control => control.Text ?? string.Empty))}]");
        var editor = editors[0];
        Require(editor.Text == row.FramesInfo, "frame editor value");
        Require(grid.CancelEdit(DataGridEditingUnit.Cell), "frame editor could not cancel");

        viewModel.SetFrameOptions(frameRateIndex: 1, roundFrames: false);
        row = viewModel.Rows[0];
        var previewReady = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        PropertyChangedEventHandler onPropertyChanged = (_, args) =>
        {
            if (args.PropertyName == nameof(viewModel.CanApplyContentPreview)
                && viewModel.CanApplyContentPreview)
            {
                previewReady.TrySetResult(true);
            }
        };
        viewModel.PropertyChanged += onPropertyChanged;
        viewModel.Expression = "t + 1";
        try
        {
            await previewReady.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally
        {
            viewModel.PropertyChanged -= onPropertyChanged;
        }
        Require(viewModel.CanApplyContentPreview, "frame candidate preview availability");
        Require(row.PreviewBeforeFramePresentation is not null
            && row.PreviewCandidateFramePresentation is not null
            && row.PreviewBeforeFramePresentation.PlainNumericText
                != row.PreviewCandidateFramePresentation.PlainNumericText,
            "frame candidate values must differ from the source values");
        grid.ScrollIntoView(row, framesColumn);
        grid.UpdateLayout();
        foreach (var presentation in new[]
            { row.PreviewBeforeFramePresentation, row.PreviewCandidateFramePresentation })
        {
            var previewViews = grid.GetVisualDescendants().OfType<FramePresentationView>()
                .Where(control => control.IsEffectivelyVisible
                    && control.Classes.Contains("framePreview")
                    && control.GetVisualAncestors().OfType<DataGridCell>()
                        .Any(cell => ReferenceEquals(cell.DataContext, row))
                    && Equals(control.Presentation, presentation))
                .ToArray();
            Require(previewViews.Length == 1,
                $"candidate frame view count={previewViews.Length}; expected={presentation?.PlainNumericText}; " +
                $"views=[{string.Join("; ", grid.GetVisualDescendants().OfType<FramePresentationView>()
                    .Select(DescribeFrameView))}]");
            var previewView = previewViews[0];
            RequireFrameText(previewView, presentation, "candidate frame display");
        }
        Console.WriteLine("[frame-trim-probe] normal, editor, and candidate frame values passed");
    }

    private static string DescribeFrameView(FramePresentationView view) =>
        $"visible={view.IsEffectivelyVisible}, preview={view.Classes.Contains("framePreview")}, " +
        $"value={view.Presentation?.PlainNumericText ?? "<null>"}";

    private static void RequireFrameText(
        FramePresentationView view,
        FramePresentationParts? presentation,
        string operation)
    {
        var expected = presentation is null
            ? null
            : string.Concat(presentation.SignedIntegerDigits, presentation.DecimalPoint,
                presentation.NonRepeatingDigits, presentation.RepeatingDigits);
        var rendered = string.Concat(view.GetVisualDescendants().OfType<TextBlock>()
            .Select(control => control.Text));
        if (expected is null || rendered != expected)
        {
            throw new InvalidOperationException(
                $"Frame trimmed probe failed: {operation}; expected '{expected}', rendered '{rendered}'.");
        }

        if (presentation is { HasRepeatingDigits: true } repeatingPresentation)
        {
            var repeatingGroup = view.FindControl<Grid>("RepeatingDigitsGroup");
            var repeatingText = view.FindControl<TextBlock>("RepeatingDigitsText");
            if (repeatingGroup?.IsVisible != true || repeatingText?.Text != repeatingPresentation.RepeatingDigits)
            {
                throw new InvalidOperationException(
                    $"Frame trimmed probe failed: {operation}; repeating digits were not rendered as " +
                    $"'{repeatingPresentation.RepeatingDigits}'.");
            }
        }
    }

    private static void Require(bool condition, string operation)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"Frame trimmed probe failed: {operation}.");
        }
    }
}

internal static class SettingsTrimProbe
{
    public static void Verify()
    {
        var settings = new ChapterToolSettings
        {
            Application = new AppSettings(Language: "en-US"),
            Theme = new ThemeSettings("ayu-dark"),
            Font = new FontSettings("Inter", "Iosevka")
        };
        var json = BrowserSettingsCodec.Serialize(settings);
        Require(BrowserSettingsCodec.TryDeserialize(json, out var restored), "settings deserialize");
        Require(restored.SchemaVersion == settings.SchemaVersion, "schema version round-trip");
        Require(restored.Application.Language == settings.Application.Language, "application settings round-trip");
        Require(restored.Theme.PresetId == settings.Theme.PresetId, "theme settings round-trip");
        Require(restored.Font == settings.Font, "font settings round-trip");
        Console.WriteLine("[settings-trim-probe] public API serialize/deserialize round-trip passed");
    }

    private static void Require(bool condition, string operation)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"Settings trimmed probe failed: {operation}.");
        }
    }
}

internal static class TextToolTrimProbe
{
    public static void Verify()
    {
        var json = "{\"name\":\"First\",\"time\":1}";
        var preferences = new ProbeExportPreferences { SaveFormat = ChapterExportFormat.Json };
        var clipboard = new ProbeClipboard();
        var viewModel = new TextToolViewModel(
            () => json,
            new TextToolOptions
            {
                FormatSelector = new TextToolFormatSelector(preferences),
                Clipboard = clipboard
            });

        Require(viewModel.Kind == TextToolKind.Json && viewModel.Text.Contains("\n  \"name\": \"First\"", StringComparison.Ordinal), "initial JSON formatting");
        viewModel.SelectedFormatIndex = ChapterExportFormats.IndexOf(ChapterExportFormat.Txt);
        Require(viewModel.Kind == TextToolKind.Plain && viewModel.Text == json, "format switching");
        viewModel.SelectedFormatIndex = ChapterExportFormats.IndexOf(ChapterExportFormat.Json);
        json = "{\"name\":\"Refreshed\",\"time\":2}";
        viewModel.RefreshCommand.ExecuteAsync().GetAwaiter().GetResult();
        Require(viewModel.Text.Contains("\"name\": \"Refreshed\"", StringComparison.Ordinal), "refresh");
        viewModel.CopyCommand.ExecuteAsync().GetAwaiter().GetResult();
        Require(clipboard.Text == viewModel.Text, "copy");
        Console.WriteLine("[text-tool-trim-probe] JSON formatting, format switching, refresh, and copy passed");
    }

    private static void Require(bool condition, string operation)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"Text tool trimmed probe failed: {operation}.");
        }
    }

    private sealed class ProbeExportPreferences : IExportPreferencePort
    {
        public int SaveFormatIndex
        {
            get => ChapterExportFormats.IndexOf(SaveFormat);
            set => SaveFormat = ChapterExportFormats.AtIndex(value);
        }

        public ChapterExportFormat SaveFormat { get; set; }
    }

    private sealed class ProbeClipboard : IClipboardService
    {
        public string? Text { get; private set; }

        public ValueTask<string?> GetTextAsync(CancellationToken cancellationToken) => ValueTask.FromResult(Text);

        public ValueTask SetTextAsync(string value, CancellationToken cancellationToken)
        {
            Text = value;
            return ValueTask.CompletedTask;
        }
    }
}

// Probe-only bridge: the unmodified shell still needs a path-shaped load service.
// This measures real controls and browser I/O without changing production source.
internal sealed class ProbeFiles : IFilePickerService, IChapterSourceLoader
{
    private readonly Dictionary<string, byte[]> files = new();

    public void Seed(string name, byte[] content) => files[name] = content;

    public async ValueTask<string?> PickSourceAsync(CancellationToken cancellationToken)
    {
        var json = await Bridge.Pick();
        if (string.IsNullOrEmpty(json)) return null;
        using var document = JsonDocument.Parse(json);
        var name = document.RootElement.GetProperty("name").GetString()!;
        files[name] = Convert.FromBase64String(document.RootElement.GetProperty("base64").GetString()!);
        return name;
    }
    public ValueTask<string?> PickMplsAsync(CancellationToken ct) => PickSourceAsync(ct);
    public ValueTask<ChapterTextDocument?> PickChapterNameTemplateAsync(CancellationToken ct) =>
        ValueTask.FromResult<ChapterTextDocument?>(null);
    public ValueTask<ChapterTextDocument?> PickLuaExpressionScriptAsync(CancellationToken ct) =>
        ValueTask.FromResult<ChapterTextDocument?>(null);
    public async ValueTask<ChapterImportResult> LoadAsync(
        ChapterSourceDocument source,
        IChapterImportProgressReporter? progress,
        CancellationToken ct) =>
        await new ChapterContentService().ImportAsync(
            Path.GetFileName(source.DisplayName), files[Path.GetFileName(source.DisplayName)], ct);
}

internal sealed class BrowserSave(ChapterExportService exporter) : IChapterSaveService
{
    public ValueTask<ChapterExportResult> SaveAsync(ChapterSet info, ChapterSerializationOptions options,
        string? directory, CancellationToken ct, string? sourcePath = null)
    {
        var result = exporter.Serialize(info, options);
        if (result.Success)
        {
            var encoding = OutputTextEncodings.Create(options.TextEncoding, options.EmitBom);
            var bytes = encoding.GetPreamble().Concat(encoding.GetBytes(result.Content)).ToArray();
            Bridge.Download("probe-export" + result.FileExtension, Convert.ToBase64String(bytes));
        }
        return ValueTask.FromResult(result);
    }
}

internal sealed class BrowserSettings : ISettingsStore<ChapterToolSettings>
{
    public ValueTask<ChapterToolSettings> LoadAsync(CancellationToken ct) =>
        ValueTask.FromResult(ChapterToolSettings.Default with { Application = ChapterToolSettings.Default.Application with { Language = "en-US" } });
    public ValueTask SaveAsync(ChapterToolSettings value, CancellationToken ct)
    {
        Bridge.WriteSettings(BrowserSettingsCodec.Serialize(value));
        return ValueTask.CompletedTask;
    }
    public async ValueTask UpdateAsync(Func<ChapterToolSettings, ChapterToolSettings> update, CancellationToken ct) =>
        await SaveAsync(update(await LoadAsync(ct)), ct);
}

internal sealed class BrowserFonts : IFontFamilyCatalog
{
    public IReadOnlyList<FontFamilyCatalogEntry> Families => [];
    public bool TryResolve(string? name, out string resolved) { resolved = ""; return false; }
}

internal static partial class Bridge
{
    [JSImport("renderingMode", "probe")] internal static partial string RenderingMode();
    [JSImport("pick", "probe")] internal static partial Task<string> Pick();
    [JSImport("download", "probe")] internal static partial void Download(string name, string base64);
    [JSImport("readSettings", "probe")] internal static partial string? ReadSettings();
    [JSImport("writeSettings", "probe")] internal static partial void WriteSettings(string value);
    [JSImport("ready", "probe")] internal static partial void Ready();
}

internal sealed class ProbeLogger : ILogger<MainWindowViewModel>
{
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel level) => true;
    public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState,Exception?,string> formatter) =>
        Console.WriteLine("[probe-log] " + formatter(state, exception) + (exception is null ? "" : " " + exception));
}
