namespace ChapterTool.Wasm.Services;

public sealed class BrowserAppStartup
{
    private readonly object gate = new();
    private Task? runningTask;
    private bool completed;

    public Task RunAsync(Func<Task<bool>> startAsync)
    {
        ArgumentNullException.ThrowIfNull(startAsync);

        TaskCompletionSource completion;
        lock (gate)
        {
            if (completed)
            {
                return Task.CompletedTask;
            }

            if (runningTask is not null)
            {
                return runningTask;
            }

            completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            runningTask = completion.Task;
        }

        _ = RunAttemptAsync(startAsync, completion);
        return completion.Task;
    }

    private async Task RunAttemptAsync(Func<Task<bool>> startAsync, TaskCompletionSource completion)
    {
        bool succeeded;
        try
        {
            succeeded = await startAsync();
        }
        catch (Exception exception)
        {
            lock (gate)
            {
                runningTask = null;
            }

            completion.TrySetException(exception);
            return;
        }

        lock (gate)
        {
            runningTask = null;
            completed = succeeded;
        }

        completion.TrySetResult();
    }
}
