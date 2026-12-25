using System.Windows.Input;

namespace VoidMemoryControl.App.Commands;

public sealed class RelayCommand(Action execute, Func<bool> canExecute) : ICommand
{
    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter) => canExecute();
    public void Execute(object? parameter) { if (CanExecute(parameter)) execute(); }
    public void RefreshAvailability() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
