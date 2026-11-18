using System.Runtime.Versioning;
using ChapterTool.Contracts.Configuration;
using ChapterTool.Wasm.Services;

namespace ChapterTool.Wasm.Tests;

[SupportedOSPlatform("browser")]
public sealed class BrowserFontLoadCoordinatorTests
{
    [Fact]
    public async Task RequiredFailureKeepsReadinessClosedUntilRetrySucceeds()
    {
        var loadCalls = 0;
        var applied = new List<FontSettings>();
        var coordinator = new BrowserFontLoadCoordinator(
            new FontSettings("Noto Sans", "Iosevka"),
            _ =>
            {
                if (++loadCalls == 1)
                {
                    throw new IOException("offline");
                }

                return ValueTask.CompletedTask;
            },
            (_, _) => ValueTask.CompletedTask,
            applied.Add);
        var readiness = new List<BrowserFontReadiness>();
        coordinator.StateChanged += (_, _) => readiness.Add(coordinator.Readiness);

        var first = await coordinator.EnsureRequiredFontsAsync();

        Assert.False(first.Succeeded);
        Assert.Equal(BrowserFontReadiness.Failed, coordinator.Readiness);
        Assert.False(coordinator.IsReady);
        Assert.IsType<IOException>(coordinator.Failure);
        Assert.Empty(applied);

        var retry = await coordinator.RetryRequiredFontsAsync();

        Assert.True(retry.Succeeded);
        Assert.Equal(BrowserFontReadiness.Ready, coordinator.Readiness);
        Assert.True(coordinator.IsReady);
        Assert.Equal(2, loadCalls);
        Assert.Equal(new[]
        {
            BrowserFontReadiness.Loading,
            BrowserFontReadiness.Failed,
            BrowserFontReadiness.Loading,
            BrowserFontReadiness.Ready,
        }, readiness);
        Assert.Equal(new[] { coordinator.ActivePreferences }, applied);
    }

    [Fact]
    public async Task OptionalFailureRetainsActiveAndDraftPreferencesUntilRetry()
    {
        var active = new FontSettings("Noto Sans", "Iosevka");
        var draft = new FontSettings("Optional Sans", "Optional Mono");
        var optionalCalls = 0;
        var applied = new List<FontSettings>();
        var coordinator = new BrowserFontLoadCoordinator(
            active,
            _ => ValueTask.CompletedTask,
            (_, _) =>
            {
                if (++optionalCalls == 1)
                {
                    throw new IOException("optional font unavailable");
                }

                return ValueTask.CompletedTask;
            },
            applied.Add);

        Assert.True((await coordinator.EnsureRequiredFontsAsync()).Succeeded);
        Assert.Equal(new[] { active }, applied);

        var first = await coordinator.TryApplyDraftPreferencesAsync(draft);

        Assert.False(first.Succeeded);
        Assert.Equal(active, coordinator.ActivePreferences);
        Assert.Equal(draft, coordinator.DraftPreferences);
        Assert.Equal(new[] { active }, applied);
        Assert.True(coordinator.IsReady);
        Assert.IsType<IOException>(coordinator.Failure);

        var retry = await coordinator.RetryDraftPreferencesAsync();

        Assert.True(retry.Succeeded);
        Assert.Equal(draft, coordinator.ActivePreferences);
        Assert.Equal(draft, coordinator.DraftPreferences);
        Assert.Equal(new[] { active, draft }, applied);
        Assert.Null(coordinator.Failure);
    }
}
