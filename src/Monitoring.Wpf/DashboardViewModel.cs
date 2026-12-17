using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Monitoring.Core;

namespace Monitoring.Wpf;

internal sealed class DashboardViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private const int HistoryCapacity = 60;
    private const double PlotWidth = 640;
    private const double PlotHeight = 110;
    private const double BytesPerGib = 1024d * 1024 * 1024;
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private readonly SystemMonitor _monitor;
    private readonly RollingHistory<SystemReading> _history = new(HistoryCapacity);
    private readonly AsyncCommand _start;
    private readonly AsyncCommand _pause;
    private CancellationTokenSource? _samplingCancellation;
    private Task? _samplingTask;
    private bool _disposed;
    private bool _running;
    private string _status = "Ready. Select Start to sample this PC.";

    public DashboardViewModel(SystemMonitor monitor)
    {
        _monitor = monitor;
        _start = new AsyncCommand(StartAsync, () => !IsRunning && !_disposed, ReportError);
        _pause = new AsyncCommand(PauseAsync, () => IsRunning && !_disposed, ReportError);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public ICommand StartCommand => _start;
    public ICommand PauseCommand => _pause;

    public bool IsRunning
    {
        get => _running;
        private set
        {
            _running = value;
            Changed();
            _start.Refresh();
            _pause.Refresh();
        }
    }

    public string Status
    {
        get => _status;
        private set { _status = value; Changed(); }
    }

    public string CpuValue => Latest?.CpuPercent is { } value ? $"{value:F1}%" : "N/A";
    public string MemoryValue => Latest is { } value ? $"{value.MemoryPercent:F1}%" : "N/A";
    public string MemoryDetail => Latest is { } value
        ? $"{value.UsedPhysicalBytes / BytesPerGib:F1} of {value.TotalPhysicalBytes / BytesPerGib:F1} GiB used"
        : "Waiting for the first sample";
    public string HistoryDetail => Latest is { } value
        ? $"Updated {value.ObservedAt.ToLocalTime():HH:mm:ss} · {_history.Count} of {HistoryCapacity} samples"
        : $"One sample per second · up to {HistoryCapacity} samples";

    public Geometry CpuPlot { get; private set; } = Geometry.Empty;
    public Geometry MemoryPlot { get; private set; } = Geometry.Empty;
    internal SystemReading? Latest { get; private set; }
    internal int ReadingCount => _history.Count;

    private async Task StartAsync()
    {
        using var cancellation = new CancellationTokenSource();
        _samplingCancellation = cancellation;
        IsRunning = true;
        Status = "Sampling. The first CPU reading needs two observations.";
        _samplingTask = SampleAsync(cancellation.Token);

        try
        {
            await _samplingTask;
            if (!_disposed && cancellation.IsCancellationRequested)
                Status = "Paused. Select Start to resume.";
        }
        finally
        {
            _samplingTask = null;
            _samplingCancellation = null;
            IsRunning = false;
        }
    }

    private async Task SampleAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var reading in _monitor.WatchAsync(Interval, cancellationToken))
            {
                Latest = reading;
                _history.Add(reading);
                CpuPlot = DrawHistory(item => item.CpuPercent);
                MemoryPlot = DrawHistory(item => item.MemoryPercent);
                Changed(nameof(CpuValue));
                Changed(nameof(MemoryValue));
                Changed(nameof(MemoryDetail));
                Changed(nameof(HistoryDetail));
                Changed(nameof(CpuPlot));
                Changed(nameof(MemoryPlot));

                if (reading.CpuPercent is not null)
                    Status = "Sampling local Windows counters.";
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Pause and close cancel the asynchronous loop, so no more samples are posted.
        }
        catch (Exception exception)
        {
            ReportError(exception);
        }
    }

    private async Task PauseAsync()
    {
        _samplingCancellation?.Cancel();
        if (_samplingTask is { } task)
            await task;
    }

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        _start.Refresh();
        _pause.Refresh();
        await PauseAsync();
    }

    private Geometry DrawHistory(Func<SystemReading, double?> metric)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            var index = _history.Capacity - _history.Count;
            var lineStarted = false;
            foreach (var reading in _history.InOrder())
            {
                var x = index++ * PlotWidth / (_history.Capacity - 1);
                if (metric(reading) is not { } percent)
                {
                    lineStarted = false;
                    continue;
                }

                var point = new Point(x, (100 - percent) * PlotHeight / 100);
                if (lineStarted)
                    context.LineTo(point, isStroked: true, isSmoothJoin: true);
                else
                    context.BeginFigure(point, isFilled: false, isClosed: false);
                lineStarted = true;
            }
        }

        geometry.Freeze();
        return geometry;
    }

    private void ReportError(Exception exception) =>
        Status = exception is Win32Exception native
            ? $"Windows counters could not be read (error {native.NativeErrorCode}). Select Start to retry."
            : "Sampling stopped because a counter or the dashboard could not be updated. Select Start to retry.";

    private void Changed([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
