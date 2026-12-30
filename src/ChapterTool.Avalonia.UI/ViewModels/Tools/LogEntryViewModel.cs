using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using ChapterTool.Avalonia.UI.Localization;
using ChapterTool.Contracts.PlatformPorts;
using Microsoft.Extensions.Logging;

namespace ChapterTool.Avalonia.UI.ViewModels.Tools;

public sealed record LogPropertyViewModel(string Name, string Value);

public sealed record LogHighlightRun(string Text, bool IsMatch);

public sealed class LogEntryViewModel(
    ApplicationLogEntry entry,
    IAppLocalizer localizer)
    : ObservableViewModel
{
    private const int MaxCompactSummaryLength = 180;

    private string? rawText;
    private string? searchableText;
    private string? additionalSearchableText;
    private string? compactSummary;

    public ApplicationLogEntry Entry => entry;

    public string AutomationIdentity => $"{entry.Timestamp.UtcTicks:x}-{RuntimeHelpers.GetHashCode(entry):x}";

    public string Time => entry.Timestamp.ToLocalTime().ToString("HH:mm:ss.fff");

    public string LevelText => localizer.GetString(LevelKey(entry.Level));

    public string Summary => entry.Message;

    public bool HasSummary => !string.IsNullOrWhiteSpace(Summary);

    /// <summary>
    /// Gets the short message used by the list. Multi-line details and payload text
    /// stay in the inspector so a long message cannot take over the feed.
    /// </summary>
    public string CompactSummary => compactSummary ??= CreateCompactSummary();

    public string Category => entry.Category ?? string.Empty;

    public string EventName => entry.Event.Name ?? string.Empty;

    public string EventDisplay => string.IsNullOrWhiteSpace(EventName)
        ? entry.Event.Id == 0 ? string.Empty : entry.Event.Id.ToString(CultureInfo.InvariantCulture)
        : entry.Event.Id == 0 ? EventName : $"{EventName} ({entry.Event.Id})";

    public string Operation => ExtractOperation(EventName);

    public bool HasOperation => !string.IsNullOrWhiteSpace(Operation);

    public bool HasContext => !string.IsNullOrWhiteSpace(Context);

    /// <summary>Gets concise identity that helps scan a row. The full category stays in the inspector.</summary>
    public string RowContext
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(EventDisplay))
            {
                return EventDisplay;
            }

            return ShortCategory(Category);
        }
    }

    public bool HasRowContext => !string.IsNullOrWhiteSpace(RowContext);

    public string Context
    {
        get
        {
            var parts = new List<string>(capacity: 2);
            AddContextPart(parts, EventDisplay);
            AddContextPart(parts, Category);
            return string.Join(" / ", parts);
        }
    }

    public string IdentityText => Context;

    public string AccessibleName => localizer.Format(
            "Tool.Log.EntryAccessibleName",
            new Dictionary<string, object?>
            {
                ["level"] = LevelText,
                ["summary"] = CompactSummary,
                ["time"] = Time,
                ["context"] = Context
            })
        + (HasAdditionalSearchMatch ? $" {SearchMatchIndicatorText}" : string.Empty);

    public string DetailsActionText => localizer.GetString("Tool.Log.OpenDetails");

    public string SearchMatchIndicatorText => localizer.GetString("Tool.Log.SearchMatchAdditional");

    public bool HasAdditionalSearchMatch
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(AccessibleName));
            }
        }
    }

    public IReadOnlyList<LogHighlightRun> SummaryRuns
    {
        get;
        private set => SetProperty(ref field, value);
    } = [];

    public bool HasInspectorContent => HasTechnicalDetail || HasException || HasStructuredProperties;

    public string TechnicalDetail => entry.Detail?.Trim() ?? string.Empty;

    public bool HasTechnicalDetail => !string.IsNullOrWhiteSpace(TechnicalDetail);

    public string ExceptionText => entry.Exception?.Trim() ?? string.Empty;

    public bool HasException => !string.IsNullOrWhiteSpace(ExceptionText);

    /// <summary>Gets complete, deterministic JSON for diagnostics and clipboard export.</summary>
    public string RawText => rawText ??= ApplicationLogSerializer.FormatEntryJson(entry);

    public IReadOnlyList<LogPropertyViewModel> StructuredProperties =>
        field ??= entry.Properties is not { Count: > 0 }
            ? []
            : CreateStructuredProperties();

    public bool HasStructuredProperties => StructuredProperties.Count > 0;

    public bool HasNoStructuredProperties => !HasStructuredProperties;

    public bool ShowNoDetails => !HasInspectorContent;

    public bool IsInformation => entry.Level == LogLevel.Information;

    public bool IsWarning => entry.Level == LogLevel.Warning;

    public bool IsError => entry.Level >= LogLevel.Error;

    public bool Matches(LogSeverityFilter filter) => filter switch
    {
        LogSeverityFilter.All => true,
        LogSeverityFilter.Information => entry.Level == LogLevel.Information,
        LogSeverityFilter.Warning => entry.Level == LogLevel.Warning,
        LogSeverityFilter.Error => entry.Level >= LogLevel.Error,
        _ => false
    };

    public bool MatchesSearch(string query) =>
        string.IsNullOrWhiteSpace(query) || Contains(SearchableText, query);

    public void ApplySearchHighlight(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            HasAdditionalSearchMatch = false;
            SummaryRuns = [new LogHighlightRun(CompactSummary, false)];
            return;
        }

        HasAdditionalSearchMatch = !Contains(CompactSummary, query)
            && Contains(AdditionalSearchableText, query);

        var runs = new List<LogHighlightRun>();
        var offset = 0;
        while (offset < CompactSummary.Length)
        {
            var match = CompactSummary.IndexOf(query, offset, StringComparison.OrdinalIgnoreCase);
            if (match < 0)
            {
                runs.Add(new LogHighlightRun(CompactSummary[offset..], false));
                break;
            }

            if (match > offset)
            {
                runs.Add(new LogHighlightRun(CompactSummary[offset..match], false));
            }

            runs.Add(new LogHighlightRun(CompactSummary.Substring(match, query.Length), true));
            offset = match + query.Length;
        }

        SummaryRuns = runs;
    }

    public void RefreshLocalizedProperties()
    {
        rawText = null;
        searchableText = null;
        additionalSearchableText = null;
        compactSummary = null;

        OnPropertyChanged(nameof(LevelText));
        OnPropertyChanged(nameof(DetailsActionText));
        OnPropertyChanged(nameof(SearchMatchIndicatorText));
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(HasSummary));
        OnPropertyChanged(nameof(CompactSummary));
        OnPropertyChanged(nameof(AccessibleName));
        OnPropertyChanged(nameof(RawText));
        OnPropertyChanged(nameof(TechnicalDetail));
        OnPropertyChanged(nameof(ExceptionText));
        OnPropertyChanged(nameof(StructuredProperties));
        OnPropertyChanged(nameof(Context));
        OnPropertyChanged(nameof(RowContext));
        OnPropertyChanged(nameof(IdentityText));
        OnPropertyChanged(nameof(HasContext));
        OnPropertyChanged(nameof(HasRowContext));
        ApplySearchHighlight(string.Empty);
    }

    private string SearchableText => searchableText ??= string.Join(
        Environment.NewLine,
        Summary,
        CompactSummary,
        AdditionalSearchableText);

    private string AdditionalSearchableText => additionalSearchableText ??= BuildAdditionalSearchableText();

    private string BuildAdditionalSearchableText()
    {
        var values = new List<string>
        {
            entry.Message,
            Category,
            Operation,
            EventDisplay,
            entry.Detail ?? string.Empty,
            entry.Exception ?? string.Empty
        };

        if (entry.Properties is { Count: > 0 })
        {
            foreach (var property in entry.Properties)
            {
                values.Add(property.Name);
                property.Value.AppendSearchTerms(values);
            }
        }

        return string.Join(Environment.NewLine, values);
    }

    private IReadOnlyList<LogPropertyViewModel> CreateStructuredProperties() =>
        entry.Properties!
            .Where(static property => property.Value.IsScalar)
            .Select(static property => new LogPropertyViewModel(HumanizeKey(property.Name), property.Value.ToDisplayString()))
            .ToList();

    private string CreateCompactSummary() =>
        TruncateSummary(TrimMessagePayload(Summary));

    private static string TrimMessagePayload(string value)
    {
        var index = value.IndexOf(", message='", StringComparison.Ordinal);
        return index > 0 ? value[..index].TrimEnd() : value;
    }

    private static string TruncateSummary(string value)
    {
        var normalized = value.Trim();
        return normalized.Length <= MaxCompactSummaryLength
            ? normalized
            : normalized[..(MaxCompactSummaryLength - 1)].TrimEnd() + '\u2026';
    }

    private static string ExtractOperation(string eventName)
    {
        if (string.IsNullOrWhiteSpace(eventName))
        {
            return string.Empty;
        }

        var separator = eventName.IndexOf('.');
        return separator > 0 ? eventName[..separator] : eventName;
    }

    private static string ShortCategory(string category)
    {
        if (string.IsNullOrWhiteSpace(category))
        {
            return string.Empty;
        }

        var separator = category.LastIndexOf('.');
        return separator >= 0 && separator < category.Length - 1
            ? category[(separator + 1)..]
            : category;
    }

    private static string LevelKey(LogLevel level) => level switch
    {
        LogLevel.Warning => "Tool.Log.FilterWarning",
        LogLevel.Error or LogLevel.Critical => "Tool.Log.FilterError",
        _ => "Tool.Log.FilterInformation"
    };

    private static string HumanizeKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || key[0] == '#')
        {
            return key;
        }

        if (string.Equals(key, "fps", StringComparison.OrdinalIgnoreCase))
        {
            return "FPS";
        }

        if (string.Equals(key, "id", StringComparison.OrdinalIgnoreCase))
        {
            return "ID";
        }

        var builder = new StringBuilder(key.Length + 8);
        for (var index = 0; index < key.Length; index++)
        {
            var character = key[index];
            if (index > 0 && char.IsUpper(character) && !char.IsUpper(key[index - 1]))
            {
                builder.Append(' ');
            }

            builder.Append(index == 0 ? char.ToUpperInvariant(character) : character);
        }

        return builder.ToString();
    }

    private static bool Contains(string value, string query) =>
        value.Contains(query, StringComparison.OrdinalIgnoreCase);

    private static void AddContextPart(List<string> parts, string value)
    {
        if (!string.IsNullOrWhiteSpace(value)
            && !parts.Contains(value, StringComparer.OrdinalIgnoreCase))
        {
            parts.Add(value.Trim());
        }
    }
}
