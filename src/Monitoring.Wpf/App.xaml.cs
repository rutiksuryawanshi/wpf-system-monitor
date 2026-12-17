using System.Windows;
using Monitoring.Core;

namespace Monitoring.Wpf;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var smoke = e.Args.Length == 1 && e.Args[0] == "--smoke-test";
        var smokeWithCapture = e.Args.Length == 3 &&
            e.Args[0] == "--smoke-test" && e.Args[1] == "--capture-dir";
        if (e.Args.Length != 0 && !smoke && !smokeWithCapture)
        {
            SmokeCapture.ReportFailure("Usage: Monitoring.Wpf [--smoke-test [--capture-dir <path>]]");
            Shutdown(2);
            return;
        }

        SmokeCapture? capture = null;
        try
        {
            if (smokeWithCapture)
                capture = SmokeCapture.Create(e.Args[2]);

            // Constructor injection keeps the VM and portable monitor independent of native APIs.
            var viewModel = new DashboardViewModel(new SystemMonitor(new WindowsCounterSource()));
            var window = new MainWindow(viewModel);
            MainWindow = window;

            if (!smoke && !smokeWithCapture)
            {
                window.Show();
                return;
            }

            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            window.Show();
            bool passed;
            try
            {
                passed = await window.RunSmokeTestAsync(capture);
            }
            finally
            {
                await window.CloseForSmokeTestAsync();
            }
            Shutdown(passed ? 0 : 1);
        }
        catch (Exception exception)
        {
            SmokeCapture.ReportFailure($"System Monitor failed: {exception.GetType().Name}: {exception.Message}", capture);
            if (!smoke && !smokeWithCapture)
                MessageBox.Show("The monitoring dashboard could not start.", "System Monitor");
            Shutdown(1);
        }
    }
}
