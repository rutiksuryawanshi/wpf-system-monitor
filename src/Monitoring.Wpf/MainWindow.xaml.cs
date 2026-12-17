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

    internal async Task<bool> RunSmokeTestAsync(SmokeCapture? capture = null)
    {
        var minimumReadings = capture is null ? 2 : 10;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(capture is null ? 8 : 25));
        _viewModel.StartCommand.Execute(null);
        try
        {
            while (_viewModel.IsRunning &&
                   (_viewModel.ReadingCount < minimumReadings || _viewModel.Latest?.CpuPercent is null))
                await Task.Delay(50, timeout.Token);

            await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Background);
            var observed = ReferenceEquals(DataContext, _viewModel)
                && _viewModel.ReadingCount >= minimumReadings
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

            if (capture is not null && observed)
            {
                if (!_viewModel.IsRunning)
                    throw new InvalidOperationException("Sampling stopped before the live dashboard capture.");
                await capture.CaptureWideAsync(this);
            }

            _viewModel.PauseCommand.Execute(null);
            while (_viewModel.IsRunning || !_viewModel.StartCommand.CanExecute(null))
                await Task.Delay(50, timeout.Token);

            var paused = !_viewModel.PauseCommand.CanExecute(null);
            if (!observed || !paused)
            {
                SmokeCapture.ReportFailure(
                    $"Smoke assertion failed: expected valid native readings, bound metrics/charts, and working Pause. Status: {_viewModel.Status}",
                    capture);
                return false;
            }

            if (capture is not null)
            {
                if (!_viewModel.Status.StartsWith("Paused.", StringComparison.Ordinal))
                    throw new InvalidOperationException("Sampling did not enter the paused state for the compact capture.");
                await capture.CaptureCompactAsync(this);
            }
            return true;
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            SmokeCapture.ReportFailure(
                $"Smoke test timed out waiting for Windows samples or Pause. Samples observed: {_viewModel.ReadingCount}; status: {_viewModel.Status}",
                capture);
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
