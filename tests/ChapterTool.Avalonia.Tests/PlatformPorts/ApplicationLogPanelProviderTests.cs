using ChapterTool.Avalonia.UI.Localization;
using ChapterTool.Avalonia.UI.PlatformPorts;
using ChapterTool.Avalonia.UI.ViewModels.Tools;
using ChapterTool.Contracts.PlatformPorts;
using ChapterTool.Core.Diagnostics;
using Microsoft.Extensions.Logging;

namespace ChapterTool.Avalonia.Tests.PlatformPorts;

public sealed class ApplicationLogPanelProviderTests
{
    [Fact]
    public void Shared_log_capture_has_one_identity_for_view_service_and_logger_provider()
    {
        var capture = new ApplicationLogPanelProvider();
        IApplicationLogService service = capture;
        ILoggerProvider loggerProvider = capture;
        using var viewModel = new LogToolViewModel(service, new AppLocalizationManager("en-US"));

        Assert.Same(capture, service);
        Assert.Same(capture, loggerProvider);
        loggerProvider.CreateLogger("Shared.Log.Identity").LogInformation("Shared entry");

        Assert.Equal("Shared entry", Assert.Single(viewModel.FilteredEntries).Summary);
        Assert.Same(service.Entries[0], viewModel.FilteredEntries[0].Entry);
    }

    [Fact]
    public void CapturesSeverityCategoryEventAndStructuredState()
    {
        var service = new ApplicationLogPanelProvider();
        var logger = service.CreateLogger("ChapterTool.Tests");

        logger.LogWarning(
            new EventId(42, "Log.Test"),
            "Import diagnostic {Code} at {Location}",
            ChapterDiagnosticCode.PartialParse,
            "line 5");

        var entry = Assert.Single(service.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal("ChapterTool.Tests", entry.Category);
        Assert.Equal(42, entry.EventId);
        Assert.Equal("Log.Test", entry.EventName);
        Assert.Equal("Import diagnostic Parse.Partial at line 5", entry.Message);
        Assert.Equal(ChapterDiagnosticCode.PartialParse, entry.StructuredState?["Code"]);
        Assert.Equal("line 5", entry.StructuredState?["Location"]);
    }

    [Fact]
    public void PreservesMessageArgumentsAndTechnicalDetails()
    {
        var service = new ApplicationLogPanelProvider();
        var logger = service.CreateLogger("ChapterTool.Tests");
        var state = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["operation"] = "Load",
            ["code"] = ChapterDiagnosticCode.FfprobeProcessFailed,
            ["TechnicalDetail"] = "exitCode=1 stderr=failed"
        };

        logger.Log(LogLevel.Error, new EventId(0, "Diagnostic"), state, null, static (_, _) => "Load diagnostic: code=Process.FfprobeFailed");

        var entry = Assert.Single(service.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Equal("Load diagnostic: code=Process.FfprobeFailed", entry.Message);
        Assert.Equal("Load", entry.Arguments?["operation"]);
        Assert.Equal(ChapterDiagnosticCode.FfprobeProcessFailed, entry.Arguments?["code"]);
        Assert.Equal("exitCode=1 stderr=failed", entry.TechnicalDetail);
        Assert.DoesNotContain(entry.Arguments!, pair => pair.Key == "TechnicalDetail");
    }

    [Fact]
    public void EnforcesBoundedRetentionAndClearOnlyRemovesRecentEntries()
    {
        var service = new ApplicationLogPanelProvider(capacity: 2);
        var logger = service.CreateLogger("ChapterTool.Tests");

        logger.LogInformation("First");
        logger.LogInformation("Second");
        logger.LogInformation("Third");

        Assert.Equal(["Second", "Third"], service.Entries.Select(static entry => entry.Message));

        service.Clear();
        Assert.Empty(service.Entries);

        logger.LogInformation("Fourth");
        Assert.Equal("Fourth", Assert.Single(service.Entries).Message);
    }

    [Fact]
    public void NotifiesSubscribersAfterAcceptedEntriesAreStored()
    {
        var service = new ApplicationLogPanelProvider(capacity: 2);
        var logger = service.CreateLogger("ChapterTool.Tests");
        var notifications = new List<ApplicationLogEntrySnapshot>();

        service.EntryAdded += (_, entry) =>
            notifications.Add(new ApplicationLogEntrySnapshot(entry.Message,
                [.. service.Entries.Select(static item => item.Message)]));

        logger.LogInformation("First");
        logger.LogInformation("Second");
        logger.LogInformation("Third");

        Assert.Equal(["First", "Second", "Third"], notifications.Select(static notification => notification.Message));
        Assert.Equal(["Second", "Third"], notifications[^1].CurrentHistory);
        Assert.Equal(["Second", "Third"], service.Entries.Select(static entry => entry.Message));
    }

    [Fact]
    public void DoesNotNotifyForFilteredEntries()
    {
        var service = new ApplicationLogPanelProvider(minimumLevel: LogLevel.Warning);
        var logger = service.CreateLogger("ChapterTool.Tests");
        var notifications = 0;

        service.EntryAdded += (_, _) => notifications++;

        logger.LogInformation("Hidden");
        logger.LogWarning("Visible");

        Assert.Equal(1, notifications);
        Assert.Equal("Visible", Assert.Single(service.Entries).Message);
    }

    [Fact]
    public void ClearDoesNotDisableFutureNotifications()
    {
        var service = new ApplicationLogPanelProvider();
        var logger = service.CreateLogger("ChapterTool.Tests");
        var messages = new List<string>();

        service.EntryAdded += (_, entry) => messages.Add(entry.Message);

        logger.LogInformation("Before clear");
        service.Clear();
        logger.LogInformation("After clear");

        Assert.Equal(["Before clear", "After clear"], messages);
        Assert.Equal("After clear", Assert.Single(service.Entries).Message);
    }

    [Fact]
    public void CapturesOperationFromStructuredState()
    {
        var service = new ApplicationLogPanelProvider();
        var logger = service.CreateLogger("ChapterTool.Tests");
        var state = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["operation"] = "Load",
            ["success"] = true
        };

        logger.Log(LogLevel.Information, new EventId(0), state, null, static (_, _) => "Load completed");

        var entry = Assert.Single(service.Entries);
        Assert.Equal("Load", entry.Operation);
        Assert.Equal("Load", entry.Arguments?["operation"]);
    }

    [Fact]
    public void ExplicitOperationKeyWinsOverLowercaseOperationArgument()
    {
        var service = new ApplicationLogPanelProvider();
        var logger = service.CreateLogger("ChapterTool.Tests");
        var state = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["operation"] = "ignored",
            ["Operation"] = "Save"
        };

        logger.Log(LogLevel.Information, new EventId(0), state, null, static (_, _) => "Saving chapters");

        Assert.Equal("Save", Assert.Single(service.Entries).Operation);
    }

    [Fact]
    public void ClearRaisesClearedEvent()
    {
        var service = new ApplicationLogPanelProvider();
        service.CreateLogger("ChapterTool.Tests").LogInformation("First");
        var cleared = 0;

        service.Cleared += (_, _) => cleared++;

        service.Clear();

        Assert.Equal(1, cleared);
        Assert.Empty(service.Entries);
    }

    [Fact]
    public void ConcurrentReadsAndWritesKeepABoundedSnapshot()
    {
        var service = new ApplicationLogPanelProvider(capacity: 50);
        var logger = service.CreateLogger("ChapterTool.Tests");

        Parallel.For(0, 500, index =>
        {
            logger.LogInformation("Entry {Index}", index);
            _ = service.Entries.Count;
        });

        var snapshot = service.Entries;
        Assert.Equal(50, snapshot.Count);
        Assert.All(snapshot, static entry => Assert.StartsWith("Entry ", entry.Message, StringComparison.Ordinal));
    }

    private sealed record ApplicationLogEntrySnapshot(string Message, IReadOnlyList<string> CurrentHistory);
}
