namespace LocalLeaf.Core;

// A document can have one active compiler, package check or export job.
public sealed class OperationsViewModel : ViewModelBase
{
    private readonly List<EditorCommand> commands = [];
    private CancellationTokenSource? current;

    public bool IsIdle => current == null;
    public bool IsClosing
    {
        get; private set;
    }
    public bool Cancelling => current?.IsCancellationRequested == true;
    public event Action? Completed;
    public event Action? CloseReady;

    public EditorCommand Command(Action action, Func<bool>? canExecute = null, bool allowBusy = false)
    {
        var command = new EditorCommand(action, () => !IsClosing && (allowBusy || IsIdle) && (canExecute?.Invoke() ?? true));
        commands.Add(command);
        return command;
    }

    public void RefreshCommands()
    {
        foreach (var command in commands)
        {
            command.Refresh();
        }
    }

    public void Cancel() => current?.Cancel();

    public void Close()
    {
        IsClosing = true;
        Cancel();
        RefreshCommands();
    }

    public async Task RunAsync(Func<CancellationToken, Task> action)
    {
        if (!IsIdle || IsClosing)
        {
            return;
        }

        using var job = new CancellationTokenSource();
        current = job;
        Changed(nameof(IsIdle));
        RefreshCommands();
        try
        {
            await action(job.Token);
        }
        finally
        {
            current = null;
            Changed(nameof(IsIdle));
            RefreshCommands();
            if (IsClosing)
            {
                CloseReady?.Invoke();
            }
            else
            {
                Completed?.Invoke();
            }
        }
    }
}
