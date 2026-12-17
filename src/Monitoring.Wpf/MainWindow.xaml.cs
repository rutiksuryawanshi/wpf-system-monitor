using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;

namespace Monitoring.Wpf;

public partial class MainWindow : Window
{
    private readonly DashboardViewModel _viewModel;
    private bool _closing;
    private bool _canClose;

    internal MainWindow(DashboardViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = _viewModel;
    }

    private async void OnClosing(object? sender, CancelEventArgs args)
    {
        if (_canClose)
            return;

        args.Cancel = true;
        if (_closing)
            return;

        _closing = true;
        // Close on a later dispatcher turn, never recursively inside the first Closing event.
        await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Background);
        await _viewModel.DisposeAsync();
        _canClose = true;
        Close();
    }

    internal async Task<bool> RunSmokeTestAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        _viewModel.StartCommand.Execute(null);
        try
        {
            while (_viewModel.IsRunning && _viewModel.Latest?.CpuPercent is null)
                await Task.Delay(50, timeout.Token);

            await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Background);
            var observed = ReferenceEquals(DataContext, _viewModel)
                && _viewModel.ReadingCount >= 2
                && _viewModel.Latest is
                {
                    CpuPercent: >= 0 and <= 100,
                    MemoryPercent: >= 0 and <= 100,
                    TotalPhysicalBytes: > 0
                }
                && CpuValueText.Text.EndsWith('%')
                && MemoryValueText.Text.EndsWith('%')
                && ReferenceEquals(CpuChart.Data, _viewModel.CpuPlot)
                && ReferenceEquals(MemoryChart.Data, _viewModel.MemoryPlot);

            _viewModel.PauseCommand.Execute(null);
            while (_viewModel.IsRunning || !_viewModel.StartCommand.CanExecute(null))
                await Task.Delay(50, timeout.Token);

            return observed && !_viewModel.PauseCommand.CanExecute(null);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    internal async Task CloseForSmokeTestAsync()
    {
        await _viewModel.DisposeAsync();
        _canClose = true;
        Close();
    }
}
