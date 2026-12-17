using System.ComponentModel;
using System.Runtime.InteropServices;
using Monitoring.Core;

namespace Monitoring.Wpf;

internal sealed partial class WindowsCounterSource : ISystemCounterSource
{
    public ValueTask<SystemCounters> ReadAsync(CancellationToken cancellationToken) =>
        new(Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!GetSystemTimes(out var idle, out var kernel, out var user))
                throw new Win32Exception(Marshal.GetLastPInvokeError());

            var memory = new NativeMemoryStatus { Length = (uint)Marshal.SizeOf<NativeMemoryStatus>() };
            if (!GlobalMemoryStatusEx(ref memory))
                throw new Win32Exception(Marshal.GetLastPInvokeError());

            return new SystemCounters(
                DateTimeOffset.UtcNow, idle.Value, kernel.Value, user.Value,
                memory.TotalPhysical, memory.AvailablePhysical);
        }, cancellationToken));

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemTimes(out NativeFileTime idle, out NativeFileTime kernel, out NativeFileTime user);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalMemoryStatusEx(ref NativeMemoryStatus memory);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeFileTime
    {
        public uint Low;
        public uint High;
        public readonly ulong Value => ((ulong)High << 32) | Low;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMemoryStatus
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhysical;
        public ulong AvailablePhysical;
        public ulong TotalPageFile;
        public ulong AvailablePageFile;
        public ulong TotalVirtual;
        public ulong AvailableVirtual;
        public ulong AvailableExtendedVirtual;
    }
}
