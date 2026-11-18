using ChapterTool.Contracts.Configuration;

namespace ChapterTool.Wasm.Services;

public enum BrowserFontReadiness
{
    NotStarted,
    Loading,
    Ready,
    Failed,
}

public sealed record BrowserFontLoadResult(bool Succeeded, Exception? Error = null);

public sealed class BrowserFontLoadCoordinator
{
    private readonly Func<CancellationToken, ValueTask> loadRequiredFontsAsync;
    private readonly Func<FontSettings, CancellationToken, ValueTask> loadOptionalFontsAsync;
    private readonly Action<FontSettings> applyFontSettings;
    private readonly SemaphoreSlim gate = new(1, 1);

    public BrowserFontLoadCoordinator(
        FontSettings savedPreferences,
        Func<CancellationToken, ValueTask> loadRequiredFontsAsync,
        Func<FontSettings, CancellationToken, ValueTask> loadOptionalFontsAsync,
        Action<FontSettings> applyFontSettings)
    {
        ArgumentNullException.ThrowIfNull(loadRequiredFontsAsync);
        ArgumentNullException.ThrowIfNull(loadOptionalFontsAsync);
        ArgumentNullException.ThrowIfNull(applyFontSettings);

        ActivePreferences = FontSettings.Normalize(savedPreferences);
        DraftPreferences = ActivePreferences;
        this.loadRequiredFontsAsync = loadRequiredFontsAsync;
        this.loadOptionalFontsAsync = loadOptionalFontsAsync;
        this.applyFontSettings = applyFontSettings;
    }

    public event EventHandler? StateChanged;

    public BrowserFontReadiness Readiness { get; private set; }

    public bool IsReady => Readiness == BrowserFontReadiness.Ready;

    public Exception? Failure => RequiredFailure ?? OptionalFailure;

    public Exception? RequiredFailure { get; private set; }

    public Exception? OptionalFailure { get; private set; }

    public FontSettings ActivePreferences { get; private set; }

    public FontSettings DraftPreferences { get; private set; }

    public async ValueTask<BrowserFontLoadResult> EnsureRequiredFontsAsync(
        CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (IsReady)
            {
                return new BrowserFontLoadResult(true);
            }

            SetReadiness(BrowserFontReadiness.Loading, failure: null);
            try
            {
                await loadRequiredFontsAsync(cancellationToken);
                applyFontSettings(ActivePreferences);
                SetReadiness(BrowserFontReadiness.Ready, failure: null);
                return new BrowserFontLoadResult(true);
            }
            catch (Exception error)
            {
                SetReadiness(BrowserFontReadiness.Failed, error);
                return new BrowserFontLoadResult(false, error);
            }
        }
        finally
        {
            gate.Release();
        }
    }

    public ValueTask<BrowserFontLoadResult> RetryRequiredFontsAsync(
        CancellationToken cancellationToken = default) =>
        EnsureRequiredFontsAsync(cancellationToken);

    public void SetDraftPreferences(FontSettings preferences)
    {
        DraftPreferences = FontSettings.Normalize(preferences);
        OptionalFailure = null;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public async ValueTask<BrowserFontLoadResult> TryApplyDraftPreferencesAsync(
        FontSettings preferences,
        CancellationToken cancellationToken = default)
    {
        var requestedPreferences = FontSettings.Normalize(preferences);
        SetDraftPreferences(requestedPreferences);
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (!IsReady)
            {
                return new BrowserFontLoadResult(false, RequiredFailure);
            }

            try
            {
                await loadOptionalFontsAsync(requestedPreferences, cancellationToken);
                applyFontSettings(requestedPreferences);
                ActivePreferences = requestedPreferences;
                OptionalFailure = null;
                StateChanged?.Invoke(this, EventArgs.Empty);
                return new BrowserFontLoadResult(true);
            }
            catch (Exception error)
            {
                OptionalFailure = error;
                StateChanged?.Invoke(this, EventArgs.Empty);
                return new BrowserFontLoadResult(false, error);
            }
        }
        finally
        {
            gate.Release();
        }
    }

    public ValueTask<BrowserFontLoadResult> RetryDraftPreferencesAsync(
        CancellationToken cancellationToken = default) =>
        TryApplyDraftPreferencesAsync(DraftPreferences, cancellationToken);

    private void SetReadiness(BrowserFontReadiness readiness, Exception? failure)
    {
        Readiness = readiness;
        RequiredFailure = failure;
        if (readiness == BrowserFontReadiness.Ready)
        {
            OptionalFailure = null;
        }
        StateChanged?.Invoke(this, EventArgs.Empty);
    }
}
