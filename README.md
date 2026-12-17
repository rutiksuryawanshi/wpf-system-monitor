# WPF System Monitoring Dashboard

A Windows desktop portfolio project that shows live CPU and physical memory use without running a separate service. It demonstrates how a WPF dashboard can sample native Windows counters in the background, update the UI through data binding, and stop cleanly when paused or closed.

## Features

- CPU usage and physical memory usage sampled once per second.
- Separate trend charts with the last 60 samples in memory.
- Start and Pause commands, with a clear message when sampling fails.
- MVVM with XAML binding, `INotifyPropertyChanged`, `ICommand`, and constructor injection.
- No network calls, telemetry, admin privileges, persisted readings, or third-party charting library.

The first CPU sample shows **N/A** while the app collects a baseline. Physical memory is shown as used GiB out of total GiB.

## Run on Windows

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on a [supported Windows version](https://learn.microsoft.com/dotnet/core/install/windows). Clone this repository or extract a source ZIP. From the project root:

```powershell
dotnet run --project src/Monitoring.Wpf -c Release
```

Select **Start**, wait for at least two samples, then select **Pause**. The latest readings should remain visible while paused. Select **Start** again to resume, or close the window to stop sampling.

## Architecture

```mermaid
flowchart LR
    U[WPF window] -->|commands and bindings| V[Dashboard view model]
    V -->|cancelable async samples| S[System monitor]
    S -->|counter source interface| W[Windows native adapter]
    W --> K[GetSystemTimes / GlobalMemoryStatusEx]
    V --> H[Bounded history and chart shapes]
    T[Portable tests] --> S
```

| Path | Responsibility |
| --- | --- |
| `src/Monitoring.Wpf` | WPF window, MVVM commands, chart rendering, and Windows counter adapter |
| `src/Monitoring.Core` | Counter-to-percentage calculation, bounded history, and sampling loop |
| `tests/Monitoring.Core.Tests` | Deterministic tests with synthetic counter readings |

Windows [GetSystemTimes](https://learn.microsoft.com/windows/win32/api/processthreadsapi/nf-processthreadsapi-getsystemtimes) includes idle time in the kernel counter. CPU usage is the busy portion of the change in kernel plus user time, not a percentage of wall-clock time. Memory usage is total physical memory minus available physical memory from [GlobalMemoryStatusEx](https://learn.microsoft.com/windows/win32/api/sysinfoapi/nf-sysinfoapi-globalmemorystatusex).

## Verify

Run the portable core tests on Windows or Linux:

```sh
dotnet run --project tests/Monitoring.Core.Tests -c Release
```

On Windows, build the full solution and exercise the real window and native counters:

```powershell
dotnet build SystemMonitoringDashboard.slnx -c Release
dotnet run --project src/Monitoring.Wpf -c Release -- --smoke-test
```

The automated Windows smoke test starts sampling, checks live CPU and memory readings and their bindings, exercises Pause, and closes the window. A zero exit code means the check passed. It does not replace manual accessibility or visual review. The GitHub Actions workflow separates the Linux core tests from the Windows build and smoke test.

On Linux, `dotnet build SystemMonitoringDashboard.slnx -c Release -p:EnableWindowsTargeting=true` can compile the Windows project, but the desktop app cannot run there.

## Known limitations and next steps

- On systems with more than 64 logical processors, the CPU counter may cover only the calling thread’s processor group. It is not a whole-machine aggregate in that configuration.
- Charts show recent samples only. There is no disk/network monitoring, export, or process-level breakdown.
- Next: review keyboard and high-DPI behavior on an interactive Windows desktop, then add a per-process view if it stays responsive.

Independent project using documented Windows APIs. No employer code or data is included. No license is assigned yet.
