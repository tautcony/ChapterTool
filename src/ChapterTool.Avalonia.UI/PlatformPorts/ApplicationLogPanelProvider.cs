using ChapterTool.Contracts.PlatformPorts;
using Microsoft.Extensions.Logging;

namespace ChapterTool.Avalonia.UI.PlatformPorts;

/// <summary>
/// Narrow state used exclusively for log entries that attach multi-line details or
/// nested structured properties outside a single-line <c>[LoggerMessage]</c> template
/// (import summaries and diagnostics).
/// </summary>
internal readonly record struct RichLogState(
    string Message,
    string? Detail = null,
    IReadOnlyList<LogProperty>? Properties = null)
{
    public override string ToString() => Message;
}

public sealed class ApplicationLogPanelProvider(
    int capacity = ApplicationLogPanelProvider.DefaultCapacity,
    LogLevel minimumLevel = LogLevel.Information)
    : IApplicationLogService, ILoggerProvider
{
    private const int DefaultCapacity = 500;
    private readonly Lock gate = new();
    private readonly int capacity = Math.Max(1, capacity);
    private readonly LogLevel minimumLevel = minimumLevel;
    private readonly List<ApplicationLogEntry> entries = [];

    public event EventHandler<ApplicationLogEntry>? EntryAdded;

    public event EventHandler? Cleared;

    public IReadOnlyList<ApplicationLogEntry> Entries
    {
        get
        {
            lock (gate)
            {
                return [.. entries];
            }
        }
    }

    public ILogger CreateLogger(string categoryName) => new ApplicationLogPanelLogger(this, categoryName);

    public void Clear()
    {
        lock (gate)
        {
            entries.Clear();
        }

        Cleared?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
    }

    private void Capture<TState>(
        string category,
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (logLevel < minimumLevel || logLevel == LogLevel.None)
        {
            return;
        }

        string? detail = null;
        IReadOnlyList<LogProperty>? properties;
        if (state is RichLogState richState)
        {
            detail = string.IsNullOrWhiteSpace(richState.Detail) ? null : richState.Detail;
            properties = richState.Properties;
        }
        else
        {
            properties = ExtractProperties(state);
        }

        var message = formatter(state, exception).Trim();
        if (string.IsNullOrWhiteSpace(message) && exception is null)
        {
            return;
        }

        var entry = new ApplicationLogEntry(
            DateTimeOffset.Now,
            logLevel,
            string.IsNullOrWhiteSpace(message) ? exception!.Message : message,
            category,
            eventId,
            detail,
            exception?.ToString(),
            properties);

        lock (gate)
        {
            entries.Add(entry);
            if (entries.Count > capacity)
            {
                entries.RemoveRange(0, entries.Count - capacity);
            }
        }

        EntryAdded?.Invoke(this, entry);
    }

    private static IReadOnlyList<LogProperty>? ExtractProperties<TState>(TState state)
    {
        if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
        {
            List<LogProperty>? properties = null;
            foreach (var (key, value) in pairs)
            {
                if (string.Equals(key, "{OriginalFormat}", StringComparison.Ordinal))
                {
                    continue;
                }

                properties ??= [];
                properties.Add(new LogProperty(key, LogValue.FromObject(value)));
            }

            return properties;
        }

        return state is null
            ? null
            : [new LogProperty("State", LogValue.FromObject(state))];
    }

    private sealed class ApplicationLogPanelLogger(ApplicationLogPanelProvider owner, string category) : ILogger
    {
        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull =>
            NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= owner.minimumLevel && logLevel != LogLevel.None;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            owner.Capture(category, logLevel, eventId, state, exception, formatter);
    }

    private sealed class NullScope : IDisposable
    {
        public static readonly NullScope Instance = new();

        public void Dispose()
        {
        }
    }
}
