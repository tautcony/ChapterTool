using Avalonia.Controls;
using ChapterTool.Avalonia.UI.Localization;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Avalonia.UI.PlatformPorts.SessionPorts;
using ChapterTool.Avalonia.UI.ViewModels;
using ChapterTool.Contracts.Configuration;
using ChapterTool.Contracts.PlatformPorts;
using ChapterTool.Core.Exporting;

namespace ChapterTool.Avalonia.Tests.PlatformPorts;

public sealed class AuxiliaryToolContractTests
{
    [Fact]
    public void Tool_ids_use_ordinal_case_insensitive_equality()
    {
        var lower = new ToolId("custom-tool");
        var upper = new ToolId("CUSTOM-TOOL");

        Assert.Equal(lower, upper);
        Assert.Equal(lower.GetHashCode(), upper.GetHashCode());
    }

    [Fact]
    public void Catalog_rejects_duplicate_identifiers()
    {
        var descriptor = Descriptor(new ToolId("duplicate"));

        Assert.Throws<ArgumentException>(() => new ToolCatalog([descriptor, descriptor]));
    }

    [Fact]
    public async Task Embedded_host_uses_custom_descriptor_and_reuses_content()
    {
        var presenter = new EmbeddedToolPresenter();
        var state = new DisposableState();
        Action? closeTool = null;
        var descriptor = new ToolDescriptor(
            new ToolId("custom-tool"),
            "Tool.Custom.Title",
            new ToolSizeConstraints(),
            ToolRefreshPolicy.Reuse,
            context =>
            {
                closeTool = context.CloseTool;
                return new Border { DataContext = state };
            });
        var host = new EmbeddedAuxiliaryToolHost(
            new ToolCatalog([descriptor]),
            presenter,
            request => new ToolCreationContext(
                null!,
                null!,
                null!,
                null!,
                null!,
                null!,
                null!,
                null!,
                null!,
                string.Empty,
                null!,
                null!,
                CloseTool: request.CloseTool));

        var request = new AuxiliaryToolRequest(null!, null!, new RuntimeCapabilities(
            RuntimeSourceMode.LocalPath,
            RuntimeOutputMode.Directory,
            RuntimeSecondarySurfaceMode.InView,
            CanReadClipboard: false,
            CanWriteClipboard: false,
            CanConfigureExternalTools: false,
            CanRunExternalProcesses: false,
            CanOpenLocalPaths: false));
        var firstResult = await host.OpenAsync(new ToolId("CUSTOM-TOOL"), request, CancellationToken.None);
        var firstContent = presenter.Content;
        var secondResult = await host.OpenAsync(new ToolId("custom-tool"), request, CancellationToken.None);

        Assert.Equal(AuxiliaryToolResultKind.Opened, firstResult.Kind);
        Assert.Equal(AuxiliaryToolResultKind.Activated, secondResult.Kind);
        Assert.Same(firstContent, presenter.Content);

        Assert.NotNull(closeTool);
        closeTool!();

        Assert.Null(presenter.Content);
        Assert.True(state.IsDisposed);
    }

    [Fact]
    public async Task Unknown_embedded_tool_returns_safe_result()
    {
        var presenter = new EmbeddedToolPresenter();
        var host = new EmbeddedAuxiliaryToolHost(
            new ToolCatalog([]),
            presenter,
            _ => null!);

        var result = await host.OpenAsync(
            "missing-tool",
            new AuxiliaryToolRequest(null!, null!, new RuntimeCapabilities(
                RuntimeSourceMode.LocalPath,
                RuntimeOutputMode.Directory,
                RuntimeSecondarySurfaceMode.InView,
                CanReadClipboard: false,
                CanWriteClipboard: false,
                CanConfigureExternalTools: false,
                CanRunExternalProcesses: false,
                CanOpenLocalPaths: false)),
            CancellationToken.None);

        Assert.Equal(AuxiliaryToolResultKind.Unknown, result.Kind);
        Assert.Null(presenter.Content);
    }

    [Fact]
    public async Task Embedded_settings_close_keeps_the_surface_open_when_save_fails()
    {
        var localizer = new AppLocalizationManager("en-US");
        var store = new FailingSettingsStore();
        var settings = new SettingsToolViewModel(new FakePreferenceSink(localizer), store, localizer, autoLoad: false);
        settings.SaveDirectory = "unsaved";
        var presenter = new EmbeddedToolPresenter();
        var confirmation = new SaveSettingsConfirmation();
        var descriptor = new ToolDescriptor(
            ToolIds.Settings,
            "Tool.Settings.Title",
            new ToolSizeConstraints(),
            ToolRefreshPolicy.Reuse,
            _ => new Border { DataContext = settings },
            RequiresCloseConfirmation: true);
        var otherToolCreated = 0;
        var otherDescriptor = new ToolDescriptor(
            new ToolId("other-tool"),
            "Tool.Other.Title",
            new ToolSizeConstraints(),
            ToolRefreshPolicy.Reuse,
            _ =>
            {
                otherToolCreated++;
                return new Border();
            });
        using var host = new EmbeddedAuxiliaryToolHost(
            new ToolCatalog([descriptor, otherDescriptor]),
            presenter,
            _ => null!,
            confirmation);
        var request = new AuxiliaryToolRequest(null!, localizer, new RuntimeCapabilities(
            RuntimeSourceMode.LocalPath,
            RuntimeOutputMode.Directory,
            RuntimeSecondarySurfaceMode.InView,
            CanReadClipboard: false,
            CanWriteClipboard: false,
            CanConfigureExternalTools: false,
            CanRunExternalProcesses: false,
            CanOpenLocalPaths: false));
        await host.OpenAsync(ToolIds.Settings, request, CancellationToken.None);

        AuxiliaryToolResult? switchResult = null;
        var exception = await Record.ExceptionAsync(async () =>
            switchResult = await host.OpenAsync("other-tool", request, CancellationToken.None));

        Assert.Null(exception);
        Assert.Equal(AuxiliaryToolResultKind.Activated, switchResult!.Kind);
        Assert.Equal(ToolIds.Settings, presenter.ToolId);
        Assert.Same(settings, presenter.Content!.DataContext);
        Assert.True(settings.HasUnsavedChanges);
        Assert.NotNull(settings.SaveCommand.ExecutionError);
        Assert.Equal(0, otherToolCreated);
    }

    [Theory]
    [InlineData(SettingsCloseAction.Save, AuxiliaryToolResultKind.Opened, 1)]
    [InlineData(SettingsCloseAction.Discard, AuxiliaryToolResultKind.Opened, 0)]
    [InlineData(SettingsCloseAction.Cancel, AuxiliaryToolResultKind.Activated, 0)]
    public async Task Embedded_tool_switch_uses_typed_settings_close_decision(
        SettingsCloseAction action,
        AuxiliaryToolResultKind expectedResult,
        int expectedSaveCount)
    {
        var localizer = new AppLocalizationManager("en-US");
        var store = new SuccessfulSettingsStore();
        var settings = new SettingsToolViewModel(new FakePreferenceSink(localizer), store, localizer, autoLoad: false)
        {
            SaveDirectory = "draft-output"
        };
        var draftSaveDirectory = settings.SaveDirectory;
        Assert.Equal(Path.GetFullPath("draft-output"), draftSaveDirectory);
        var presenter = new EmbeddedToolPresenter();
        var confirmation = new FixedSettingsCloseConfirmation(action);
        var settingsDescriptor = new ToolDescriptor(
            ToolIds.Settings,
            "Tool.Settings.Title",
            new ToolSizeConstraints(),
            ToolRefreshPolicy.Reuse,
            _ => new Border { DataContext = settings },
            RequiresCloseConfirmation: true);
        var otherToolCreated = 0;
        var otherDescriptor = new ToolDescriptor(
            new ToolId("other-tool"),
            "Tool.Other.Title",
            new ToolSizeConstraints(),
            ToolRefreshPolicy.Reuse,
            _ =>
            {
                otherToolCreated++;
                return new Border();
            });
        using var host = new EmbeddedAuxiliaryToolHost(
            new ToolCatalog([settingsDescriptor, otherDescriptor]),
            presenter,
            _ => null!,
            confirmation);
        var request = new AuxiliaryToolRequest(null!, localizer, new RuntimeCapabilities(
            RuntimeSourceMode.LocalPath,
            RuntimeOutputMode.Directory,
            RuntimeSecondarySurfaceMode.InView,
            CanReadClipboard: false,
            CanWriteClipboard: false,
            CanConfigureExternalTools: false,
            CanRunExternalProcesses: false,
            CanOpenLocalPaths: false));

        await host.OpenAsync(ToolIds.Settings, request, CancellationToken.None);
        var originalSurface = presenter.Content;
        var result = await host.OpenAsync("other-tool", request, CancellationToken.None);

        Assert.Equal(expectedResult, result.Kind);
        Assert.Equal(1, confirmation.Calls);
        Assert.Equal(ToolIds.Settings, confirmation.LastRequest!.ToolId);
        Assert.Equal(expectedSaveCount, store.Saves);
        if (action == SettingsCloseAction.Cancel)
        {
            Assert.Equal(ToolIds.Settings, presenter.ToolId);
            Assert.Same(originalSurface, presenter.Content);
            Assert.Equal(draftSaveDirectory, settings.SaveDirectory);
            Assert.True(settings.HasUnsavedChanges);
            Assert.Equal(0, otherToolCreated);
        }
        else
        {
            Assert.Equal(new ToolId("other-tool"), presenter.ToolId);
            Assert.NotSame(originalSurface, presenter.Content);
            Assert.Equal(1, otherToolCreated);
            Assert.False(settings.HasUnsavedChanges);
        }
    }

    [Fact]
    public async Task Unavailable_capability_adapters_are_safe_no_ops()
    {
        var clipboard = new UnavailableClipboardService();
        var picker = new UnavailableSettingsPickerService();
        var filePicker = new UnavailableFilePickerService();
        var shell = new UnavailableShellService();
        var locator = new UnavailableExternalToolLocator();

        Assert.Null(await clipboard.GetTextAsync(CancellationToken.None));
        await clipboard.SetTextAsync("ignored", CancellationToken.None);
        Assert.Null(await picker.PickDirectoryAsync("ignored", CancellationToken.None));
        Assert.Null(await picker.PickExecutableAsync("ignored", CancellationToken.None));
        Assert.Null(await filePicker.PickSourceAsync(CancellationToken.None));
        await shell.OpenAsync("ignored", CancellationToken.None);
        await shell.RevealInFolderAsync("ignored", CancellationToken.None);
        await shell.OpenTerminalAsync("ignored", CancellationToken.None);
        Assert.False((await locator.LocateAsync("ignored", CancellationToken.None)).Found);
    }

    private static ToolDescriptor Descriptor(ToolId id) =>
        new(id, "Tool.Test.Title", new ToolSizeConstraints(), ToolRefreshPolicy.Reuse, _ => new Border());

    private sealed class DisposableState : IDisposable
    {
        public bool IsDisposed { get; private set; }

        public void Dispose() => IsDisposed = true;
    }

    private sealed class SaveSettingsConfirmation : ISettingsCloseConfirmationPort
    {
        public ValueTask<SettingsCloseResult> ConfirmCloseAsync(SettingsCloseRequest request, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new SettingsCloseResult(SettingsCloseAction.Save));
    }

    private sealed class FixedSettingsCloseConfirmation(SettingsCloseAction action) : ISettingsCloseConfirmationPort
    {
        public int Calls { get; private set; }

        public SettingsCloseRequest? LastRequest { get; private set; }

        public ValueTask<SettingsCloseResult> ConfirmCloseAsync(SettingsCloseRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            LastRequest = request;
            return ValueTask.FromResult(new SettingsCloseResult(action));
        }
    }

    private sealed class FailingSettingsStore : ISettingsStore<ChapterToolSettings>
    {
        public ValueTask<ChapterToolSettings> LoadAsync(CancellationToken cancellationToken) =>
            ValueTask.FromResult(ChapterToolSettings.Default);

        public ValueTask SaveAsync(ChapterToolSettings settings, CancellationToken cancellationToken) =>
            ValueTask.FromException(new IOException("settings save failed"));

        public ValueTask UpdateAsync(
            Func<ChapterToolSettings, ChapterToolSettings> update,
            CancellationToken cancellationToken) =>
            ValueTask.FromException(new IOException("settings save failed"));
    }

    private sealed class SuccessfulSettingsStore : ISettingsStore<ChapterToolSettings>
    {
        public int Saves { get; private set; }

        public ChapterToolSettings Current { get; private set; } = ChapterToolSettings.Default;

        public ValueTask<ChapterToolSettings> LoadAsync(CancellationToken cancellationToken) => ValueTask.FromResult(Current);

        public ValueTask SaveAsync(ChapterToolSettings settings, CancellationToken cancellationToken)
        {
            Saves++;
            Current = settings;
            return ValueTask.CompletedTask;
        }

        public ValueTask UpdateAsync(Func<ChapterToolSettings, ChapterToolSettings> update, CancellationToken cancellationToken)
        {
            Current = update(Current);
            Saves++;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakePreferenceSink(IAppLocalizer localizer) : IPreferenceSink
    {
        public IAppLocalizer Localizer => localizer;

        public string UiLanguage => "en-US";

        public int SaveFormatIndex => 0;

        public string XmlLanguage => "und";

        public OutputTextEncoding OutputTextEncoding => OutputTextEncoding.Utf8;

        public decimal FrameAccuracyTolerance => 0.1m;

        public void ApplyLoadedSettings(AppSettings settings)
        {
        }

        public void ApplyLivePreferences(AppSettings settings)
        {
        }

        public ValueTask SaveUiLanguageAsync(string language, CancellationToken cancellationToken) => ValueTask.CompletedTask;
    }
}
