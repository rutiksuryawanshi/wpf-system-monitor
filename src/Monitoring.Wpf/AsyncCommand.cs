using System.Windows.Input;

namespace Monitoring.Wpf;

internal sealed class AsyncCommand(Func<Task> execute, Func<bool> allowed, Action<Exception> error) : ICommand
{
    private bool _executing;

    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter) => !_executing && allowed();

    public async void Execute(object? parameter)
    {
        if (!CanExecute(parameter))
            return;

        _executing = true;
        Refresh();
        try
        {
            await execute();
        }
        catch (Exception exception)
        {
            error(exception);
        }
        finally
        {
            _executing = false;
            Refresh();
        }
    }

    internal void Refresh() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
