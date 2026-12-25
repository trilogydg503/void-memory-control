using System.Windows.Input;

namespace VoidMemoryControl.App.Commands;

/// <summary>The owner supplies busy gating and handles operation failures.</summary>
public sealed class AsyncRelayCommand(Func<Task> execute, Func<bool> canExecute) : ICommand
{
    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter) => canExecute();
    public async void Execute(object? parameter) => await ExecuteAsync();
    public Task ExecuteAsync() => CanExecute(null) ? execute() : Task.CompletedTask;
    public void RefreshAvailability() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
