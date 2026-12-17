using Monitoring.Core;

var previous = new SystemCounters(DateTimeOffset.UnixEpoch, 20, 60, 20, 1000, 600);
var current = new SystemCounters(previous.ObservedAt.AddSeconds(1), 50, 120, 60, 1000, 350);

static void Check(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

static void Pass(string description) => Console.WriteLine($"PASS: {description}");

var first = ReadingCalculator.Calculate(previous);
Check(first.CpuPercent is null && first.MemoryPercent == 40, "First sample should not guess CPU.");
Check(first.UsedPhysicalBytes == 400 && first.TotalPhysicalBytes == 1000, "Physical memory values should be preserved.");
Pass("first sample reports physical memory without guessing CPU");

var second = ReadingCalculator.Calculate(current, previous);
Check(second.CpuPercent == 70 && second.MemoryPercent == 65, "Expected 70 CPU and 65 memory.");
Check(second.ObservedAt == current.ObservedAt, "Clock observation must be preserved.");
Check(ReadingCalculator.Calculate(current with { Idle = 120 }, previous).CpuPercent == 0, "All-idle must be zero.");
Check(ReadingCalculator.Calculate(current with { Idle = 20 }, previous).CpuPercent == 100, "Fully busy must be 100.");
Pass("Windows kernel-includes-idle formula returns 0, 70 and 100 percent for known deltas");

Check(ReadingCalculator.Calculate(previous, previous).CpuPercent is null, "Zero delta must not divide.");
Check(ReadingCalculator.Calculate(current with { Kernel = previous.Kernel - 1 }, previous).CpuPercent is null,
    "Regressed counters must not be plotted.");
Check(ReadingCalculator.Calculate(current with { Idle = 121 }, previous).CpuPercent is null,
    "Inconsistent kernel/idle counters must not be plotted.");
Pass("zero, regressed and inconsistent CPU counters are treated as unavailable");

foreach (var invalid in new[]
{
    current with { TotalPhysicalBytes = 0 },
    current with { AvailablePhysicalBytes = current.TotalPhysicalBytes + 1 }
})
{
    try
    {
        ReadingCalculator.Calculate(invalid);
        throw new InvalidOperationException("Invalid memory data should fail.");
    }
    catch (ArgumentOutOfRangeException)
    {
        // Expected: no fabricated or negative reading.
    }
}
Pass("invalid physical memory is rejected");

var history = new RollingHistory<int>(3);
foreach (var sample in Enumerable.Range(1, 100))
    history.Add(sample);
Check(history.Count == 3 && history.InOrder().SequenceEqual(new[] { 98, 99, 100 }),
    "The ring must keep only the newest entries in order.");
Pass("bounded history preserves the newest values in chronological order");

using (var cancellation = new CancellationTokenSource())
{
    var fake = new FixedCounterSource(current);
    var monitor = new SystemMonitor(fake);
    await using var iterator = monitor.WatchAsync(TimeSpan.FromDays(1), cancellation.Token).GetAsyncEnumerator();
    Check(await iterator.MoveNextAsync(), "A sample must be produced immediately.");
    var wait = iterator.MoveNextAsync().AsTask();
    cancellation.Cancel();
    try
    {
        await wait;
        throw new InvalidOperationException("Cancellation must stop the pending timer wait.");
    }
    catch (OperationCanceledException)
    {
        Check(fake.Reads == 1, "No reads should be scheduled after cancellation.");
    }
}
Pass("sampling yields immediately and cancellation interrupts the pending interval");

var broken = new SystemMonitor(new BrokenSource());
await using (var iterator = broken.WatchAsync(TimeSpan.FromSeconds(1)).GetAsyncEnumerator())
{
    try
    {
        await iterator.MoveNextAsync();
        throw new InvalidOperationException("A failing source must surface an error.");
    }
    catch (IOException)
    {
        // Expected.
    }
}
Pass("sampling propagates source failure to the UI boundary");

internal sealed class FixedCounterSource(SystemCounters sample) : ISystemCounterSource
{
    internal int Reads { get; private set; }

    public ValueTask<SystemCounters> ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Reads++;
        return ValueTask.FromResult(sample);
    }
}

internal sealed class BrokenSource : ISystemCounterSource
{
    public ValueTask<SystemCounters> ReadAsync(CancellationToken cancellationToken) =>
        ValueTask.FromException<SystemCounters>(new IOException("Synthetic counter error."));
}
