using System.Runtime.Versioning;
using ChapterTool.Wasm.Services;

namespace ChapterTool.Wasm.Tests;

[SupportedOSPlatform("browser")]
public sealed class BrowserAppStartupTests
{
    [Fact]
    public async Task RunAsync_shares_inflight_attempt_and_keeps_successful_start()
    {
        var startup = new BrowserAppStartup();
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var attemptCount = 0;
        var first = startup.RunAsync(() =>
        {
            attemptCount++;
            return completion.Task;
        });
        var second = startup.RunAsync(() =>
        {
            attemptCount++;
            return Task.FromResult(true);
        });

        Assert.Same(first, second);
        Assert.Equal(1, attemptCount);

        completion.SetResult(true);
        await Task.WhenAll(first, second);
        await startup.RunAsync(() =>
        {
            attemptCount++;
            return Task.FromResult(true);
        });

        Assert.Equal(1, attemptCount);
    }

    [Fact]
    public async Task RunAsync_retries_after_a_false_result_or_failure()
    {
        var startup = new BrowserAppStartup();
        var attemptCount = 0;

        await startup.RunAsync(() =>
        {
            attemptCount++;
            return Task.FromResult(false);
        });
        Assert.Equal(1, attemptCount);

        await Assert.ThrowsAsync<IOException>(() => startup.RunAsync(() =>
        {
            attemptCount++;
            throw new IOException("startup failed");
        }));
        Assert.Equal(2, attemptCount);

        await startup.RunAsync(() =>
        {
            attemptCount++;
            return Task.FromResult(true);
        });
        await startup.RunAsync(() =>
        {
            attemptCount++;
            return Task.FromResult(true);
        });

        Assert.Equal(3, attemptCount);
    }
}
