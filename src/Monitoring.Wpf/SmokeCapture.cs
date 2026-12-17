using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Monitoring.Wpf;

internal sealed class SmokeCapture
{
    private readonly string _directory;

    private SmokeCapture(string directory) => _directory = directory;

    internal static SmokeCapture Create(string path)
    {
        if (!OperatingSystem.IsWindows() ||
            Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
            Environment.GetEnvironmentVariable("RUNNER_OS") != "Windows" ||
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted")
            throw new InvalidOperationException(
                "Capture is restricted to a GitHub-hosted Windows Actions runner. Use --smoke-test without --capture-dir elsewhere.");

        var runnerTemp = Environment.GetEnvironmentVariable("RUNNER_TEMP");
        if (string.IsNullOrWhiteSpace(runnerTemp) || string.IsNullOrWhiteSpace(path))
            throw new InvalidOperationException("Specify a capture subdirectory under the Actions runner's RUNNER_TEMP directory.");

        var directory = Path.GetFullPath(path);
        var relative = Path.GetRelativePath(Path.GetFullPath(runnerTemp), directory);
        if (relative is "." or ".." || Path.IsPathRooted(relative) ||
            relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            throw new InvalidOperationException("The capture directory must be a subdirectory of RUNNER_TEMP.");

        Directory.CreateDirectory(directory);
        return new SmokeCapture(directory);
    }

    internal Task CaptureWideAsync(Window window) =>
        CaptureAsync(window, "dashboard-live-wide.png", windowWidth: 1000, windowHeight: 690, shouldBeSampling: true);

    internal Task CaptureCompactAsync(Window window) =>
        CaptureAsync(window, "dashboard-paused-compact.png", windowWidth: 760, windowHeight: 610, shouldBeSampling: false);

    private async Task CaptureAsync(Window window, string filename, double windowWidth, double windowHeight, bool shouldBeSampling)
    {
        if (window.Content is not ScrollViewer viewport || !window.IsVisible)
            throw new InvalidOperationException($"Cannot capture {filename}: the live dashboard viewport is not visible.");

        // Resize the real window, then wait for WPF to complete the new layout and paint.
        window.WindowState = WindowState.Normal;
        window.Width = windowWidth;
        window.Height = windowHeight;
        viewport.ScrollToTop();
        window.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        window.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.Render);

        if (window.DataContext is not DashboardViewModel dashboard ||
            dashboard.IsRunning != shouldBeSampling ||
            !shouldBeSampling && !dashboard.Status.StartsWith("Paused.", StringComparison.Ordinal))
            throw new InvalidOperationException($"Cannot capture {filename}: the dashboard left the requested live or paused state.");

        var width = (int)Math.Ceiling(viewport.ActualWidth);
        var height = (int)Math.Ceiling(viewport.ActualHeight);
        if (!viewport.IsLoaded || !viewport.IsMeasureValid || !viewport.IsArrangeValid ||
            width < windowWidth - 75 || width > windowWidth ||
            height < windowHeight - 100 || height > windowHeight)
            throw new InvalidOperationException(
                $"Cannot capture {filename}: expected a laid-out {windowWidth} × {windowHeight} DIP window, " +
                $"but the client viewport measured {width} × {height}. Check the runner's available desktop size.");

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(viewport);
        VerifyRenderedContent(bitmap, filename);

        var path = Path.Combine(_directory, filename);
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        png.Save(stream);
    }

    private static void VerifyRenderedContent(BitmapSource bitmap, string filename)
    {
        var stride = bitmap.PixelWidth * 4;
        var pixels = new byte[stride * bitmap.PixelHeight];
        bitmap.CopyPixels(pixels, stride, 0);

        var colors = new HashSet<uint>();
        for (var y = 0; y < bitmap.PixelHeight; y += 13)
        for (var x = 0; x < bitmap.PixelWidth; x += 11)
        {
            var pixel = y * stride + x * 4;
            if (pixels[pixel + 3] == byte.MaxValue)
                colors.Add(BitConverter.ToUInt32(pixels, pixel));
        }

        if (colors.Count < 5)
            throw new InvalidOperationException(
                $"Cannot save {filename}: the viewport frame appears blank or transparent. Check WPF layout and runner graphics.");
    }

    internal static void ReportFailure(string message, SmokeCapture? capture = null)
    {
        Trace.TraceError(message);
        try { Console.Error.WriteLine(message); }
        catch (IOException) { /* A GUI process may not have a console. */ }

        if (capture is null)
            return;

        try
        {
            File.AppendAllText(Path.Combine(capture._directory, "capture-diagnostic.txt"),
                message + Environment.NewLine);
        }
        catch (IOException) { /* The original failure is already reported. */ }
        catch (UnauthorizedAccessException) { /* A read-only destination cannot hold diagnostics. */ }
    }
}
