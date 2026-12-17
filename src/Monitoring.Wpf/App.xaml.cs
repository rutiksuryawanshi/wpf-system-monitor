using System.Diagnostics;
using System.Windows;
using Monitoring.Core;

namespace Monitoring.Wpf;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var smoke = e.Args.SequenceEqual(["--smoke-test"], StringComparer.Ordinal);
        if (e.Args.Length != 0 && !smoke)
        {
            Shutdown(2);
            return;
        }

        try
        {
            // Constructor injection keeps the VM and portable monitor independent of native APIs.
            var viewModel = new DashboardViewModel(new SystemMonitor(new WindowsCounterSource()));
            var window = new MainWindow(viewModel);
            MainWindow = window;

            if (!smoke)
            {
                window.Show();
                return;
            }

            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            window.Show();
            var passed = await window.RunSmokeTestAsync();
            await window.CloseForSmokeTestAsync();
            Shutdown(passed ? 0 : 1);
        }
        catch (Exception exception)
        {
            Trace.TraceError(exception.ToString());
            if (!smoke)
                MessageBox.Show("The monitoring dashboard could not start.", "System Monitor");
            Shutdown(1);
        }
    }
}
