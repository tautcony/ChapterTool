namespace ChapterTool.Avalonia.UI.PlatformPorts;

public sealed record SessionReplacementRequest(
    string SourceName,
    bool HasHistory,
    bool HasPendingContentPreview,
    bool HasUnexportedContent);

public enum SessionReplacementAction
{
    Continue,
    Cancel
}

public sealed record SessionReplacementResult(SessionReplacementAction Action);

public sealed record SettingsCloseRequest(ToolId ToolId);

public enum SettingsCloseAction
{
    Cancel,
    Save,
    Discard
}

public sealed record SettingsCloseResult(SettingsCloseAction Action);

public interface ISettingsCloseConfirmationPort
{
    ValueTask<SettingsCloseResult> ConfirmCloseAsync(SettingsCloseRequest request, CancellationToken cancellationToken);
}

public sealed class UnavailableSettingsCloseConfirmationPort : ISettingsCloseConfirmationPort
{
    public ValueTask<SettingsCloseResult> ConfirmCloseAsync(SettingsCloseRequest request, CancellationToken cancellationToken) =>
        ValueTask.FromResult(new SettingsCloseResult(SettingsCloseAction.Cancel));
}

/// <summary>Routes settings close confirmation requests to a shared in-view prompt.</summary>
public sealed class InViewSettingsCloseConfirmationPort : ISettingsCloseConfirmationPort
{
    private TaskCompletionSource<SettingsCloseResult>? pending;

    public event EventHandler<SettingsCloseConfirmationRequestedEventArgs>? ConfirmationRequested;

    public async ValueTask<SettingsCloseResult> ConfirmCloseAsync(
        SettingsCloseRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (pending is not null)
        {
            throw new InvalidOperationException("A settings close confirmation is already pending.");
        }

        var completion = new TaskCompletionSource<SettingsCloseResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        pending = completion;
        using var registration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
        try
        {
            ConfirmationRequested?.Invoke(this, new SettingsCloseConfirmationRequestedEventArgs(request, Complete));
            return await completion.Task;
        }
        finally
        {
            if (ReferenceEquals(pending, completion))
            {
                pending = null;
            }
        }
    }

    private void Complete(SettingsCloseAction action) =>
        pending?.TrySetResult(new SettingsCloseResult(action));
}

public sealed class SettingsCloseConfirmationRequestedEventArgs(
    SettingsCloseRequest request,
    Action<SettingsCloseAction> complete) : EventArgs
{
    public SettingsCloseRequest Request { get; } = request;

    public void Complete(SettingsCloseAction action) => complete(action);
}
