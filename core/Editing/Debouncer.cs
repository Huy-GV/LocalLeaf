namespace LocalLeaf.Core;

// Both scheduling and callbacks run on the editor's synchronization context.
internal sealed class Debouncer
{
    private CancellationTokenSource? pending;

    public bool IsPending => pending != null;

    public void Schedule(TimeSpan delay, Action callback)
    {
        Cancel();
        pending = new CancellationTokenSource();
        _ = WaitAsync(delay, callback, pending.Token);
    }

    public void Cancel()
    {
        pending?.Cancel();
        pending?.Dispose();
        pending = null;
    }

    private async Task WaitAsync(TimeSpan delay, Action callback, CancellationToken token)
    {
        try
        {
            if (delay == TimeSpan.Zero)
            {
                // Let AvalonEdit finish the current input event before starting TeX.
                await Task.Yield();
            }
            else
            {
                await Task.Delay(delay, token);
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (token.IsCancellationRequested)
        {
            return;
        }

        pending?.Dispose();
        pending = null;
        callback();
    }
}
