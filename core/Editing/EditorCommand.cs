using System.Windows.Input;

namespace LocalLeaf.Core;

public sealed class EditorCommand(Action execute, Func<bool> enabled) : ICommand
{
    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter) => enabled();

    public void Execute(object? parameter = null)
    {
        if (enabled())
        {
            execute();
        }
    }

    internal void Refresh() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
