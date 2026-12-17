using System.Runtime.CompilerServices;

namespace Monitoring.Core;

public readonly record struct SystemCounters(
    DateTimeOffset ObservedAt, ulong Idle, ulong Kernel, ulong User,
    ulong TotalPhysicalBytes, ulong AvailablePhysicalBytes);

public readonly record struct SystemReading(
    DateTimeOffset ObservedAt, double? CpuPercent, double MemoryPercent,
    ulong UsedPhysicalBytes, ulong TotalPhysicalBytes);

public interface ISystemCounterSource
{
    ValueTask<SystemCounters> ReadAsync(CancellationToken cancellationToken);
}

public static class ReadingCalculator
{
    public static SystemReading Calculate(SystemCounters current, SystemCounters? previous = null)
    {
        if (current.TotalPhysicalBytes == 0 || current.AvailablePhysicalBytes > current.TotalPhysicalBytes)
            throw new ArgumentOutOfRangeException(nameof(current), "Physical memory counters are inconsistent.");

        var used = current.TotalPhysicalBytes - current.AvailablePhysicalBytes;
        double? cpu = null;

        if (previous is { } prior &&
            current.Idle >= prior.Idle &&
            current.Kernel >= prior.Kernel &&
            current.User >= prior.User)
        {
            // Windows kernel time includes idle. Use relative counter deltas, not wall-clock time.
            var elapsed = (double)(current.Kernel - prior.Kernel) + (current.User - prior.User);
            var idle = current.Idle - prior.Idle;
            if (elapsed > 0 && idle <= elapsed)
                cpu = 100 * (elapsed - idle) / elapsed;
        }

        return new SystemReading(
            current.ObservedAt, cpu, (double)used / current.TotalPhysicalBytes * 100,
            used, current.TotalPhysicalBytes);
    }
}

public sealed class SystemMonitor(ISystemCounterSource source)
{
    public async IAsyncEnumerable<SystemReading> WatchAsync(
        TimeSpan interval, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var timer = new PeriodicTimer(interval);
        SystemCounters? previous = null;

        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            var current = await source.ReadAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            var reading = ReadingCalculator.Calculate(current, previous);
            previous = current;
            yield return reading;
        }
        while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false));
    }
}
