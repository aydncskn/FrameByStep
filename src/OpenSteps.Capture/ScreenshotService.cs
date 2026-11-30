using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using OpenSteps.Core.Models;
using OpenSteps.Core.Services;

namespace OpenSteps.Capture;

public sealed class ScreenshotService
{
    private readonly MonitorService _monitorService;
    private readonly WindowBoundsService _windowBoundsService;

    public ScreenshotService(MonitorService? monitorService = null, WindowBoundsService? windowBoundsService = null)
    {
        _monitorService = monitorService ?? new MonitorService();
        _windowBoundsService = windowBoundsService ?? new WindowBoundsService();
    }

    public Task<string> CaptureVirtualDesktopAsync(string sessionDirectory, int stepIndex, int clickX, int clickY, CancellationToken cancellationToken = default)
    {
        return CaptureVirtualDesktopAsync(sessionDirectory, $"step-{stepIndex:000}.png", clickX, clickY, drawHighlight: true, cancellationToken);
    }

    public async Task<string> CaptureVirtualDesktopAsync(string sessionDirectory, string fileName, int clickX, int clickY, bool drawHighlight = true, CancellationToken cancellationToken = default)
    {
        var result = await CaptureAsync(sessionDirectory, fileName, clickX, clickY, ScreenshotCaptureMode.FullVirtualDesktop, drawHighlight, cancellationToken);
        return result.FilePath;
    }

    public Task<ScreenshotCaptureResult> CaptureAsync(
        string sessionDirectory,
        int stepIndex,
        int clickX,
        int clickY,
        ScreenshotMode requestedMode,
        bool drawHighlight = true,
        CancellationToken cancellationToken = default)
    {
        return CaptureAsync(sessionDirectory, $"step-{stepIndex:000}.png", clickX, clickY, requestedMode, drawHighlight, cancellationToken);
    }

    public Task<ScreenshotCaptureResult> CaptureAsync(
        string sessionDirectory,
        int stepIndex,
        int clickX,
        int clickY,
        ScreenshotMode requestedMode,
        IntPtr targetHwnd,
        bool drawHighlight = true,
        CancellationToken cancellationToken = default)
    {
        return CaptureAsync(sessionDirectory, $"step-{stepIndex:000}.png", clickX, clickY, requestedMode, targetHwnd, drawHighlight, cancellationToken);
    }

    public Task<ScreenshotCaptureResult> CaptureAsync(
        string sessionDirectory,
        string fileName,
        int clickX,
        int clickY,
        ScreenshotMode requestedMode,
        bool drawHighlight = true,
        CancellationToken cancellationToken = default)
    {
        return CaptureAsync(sessionDirectory, fileName, clickX, clickY, requestedMode, IntPtr.Zero, drawHighlight, cancellationToken);
    }

    public Task<ScreenshotCaptureResult> CaptureAsync(
        string sessionDirectory,
        string fileName,
        int clickX,
        int clickY,
        ScreenshotMode requestedMode,
        IntPtr targetHwnd,
        bool drawHighlight = true,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(sessionDirectory);

            if (requestedMode == ScreenshotMode.ActiveWindow)
            {
                try
                {
                    return CaptureActiveWindow(sessionDirectory, fileName, clickX, clickY, targetHwnd, drawHighlight, cancellationToken);
                }
                catch (Exception ex) when (IsCaptureError(ex))
                {
                    var fullDesktop = CaptureFullDesktop(sessionDirectory, fileName, clickX, clickY, drawHighlight, cancellationToken);
                    return ScreenshotFallbackFactory.WithFallbackMetadata(fullDesktop, requestedMode, ex.Message);
                }
            }

            if (requestedMode == ScreenshotMode.ActiveMonitor)
            {
                return CaptureLegacy(sessionDirectory, fileName, clickX, clickY, ScreenshotCaptureMode.MonitorContainingClick, drawHighlight, cancellationToken);
            }

            return CaptureFullDesktop(sessionDirectory, fileName, clickX, clickY, drawHighlight, cancellationToken);
        }, cancellationToken);
    }

    public Task<ScreenshotCaptureResult> CaptureAsync(
        string sessionDirectory,
        int stepIndex,
        int clickX,
        int clickY,
        ScreenshotCaptureMode captureMode = ScreenshotCaptureMode.MonitorContainingClick,
        bool drawHighlight = true,
        CancellationToken cancellationToken = default)
    {
        return CaptureAsync(sessionDirectory, $"step-{stepIndex:000}.png", clickX, clickY, captureMode, drawHighlight, cancellationToken);
    }

    public Task<ScreenshotCaptureResult> CaptureAsync(
        string sessionDirectory,
        string fileName,
        int clickX,
        int clickY,
        ScreenshotCaptureMode captureMode,
        bool drawHighlight = true,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(sessionDirectory);
            return CaptureLegacy(sessionDirectory, fileName, clickX, clickY, captureMode, drawHighlight, cancellationToken);
        }, cancellationToken);
    }

    public Frame CaptureVisibleFrame(int x, int y, ScreenshotMode mode, IntPtr window, bool requirePointInWindow = true)
    {
        if (mode == ScreenshotMode.ActiveWindow)
        {
            try
            {
                if (window == IntPtr.Zero)
                {
                    throw new InvalidOperationException("No application window was selected.");
                }

                var frame = CaptureWindowFrame(x, y, window);
                if (!requirePointInWindow || frame.Bounds.Contains(x, y))
                {
                    return frame;
                }
                frame.Dispose();
                throw new InvalidOperationException("The screen point is outside the application window.");
            }
            catch (Exception ex) when (IsCaptureError(ex))
            {
                return CaptureScreenFrame(x, y, ScreenshotCaptureMode.MonitorContainingClick, mode, ex.Message);
            }
        }

        return CaptureScreenFrame(x, y, mode == ScreenshotMode.ActiveMonitor
            ? ScreenshotCaptureMode.MonitorContainingClick : ScreenshotCaptureMode.FullVirtualDesktop, mode);
    }

    private static bool IsCaptureError(Exception ex) => ex is InvalidOperationException or IOException
        or System.Runtime.InteropServices.ExternalException or System.ComponentModel.Win32Exception or ArgumentException;

    private ScreenshotCaptureResult CaptureActiveWindow(
        string sessionDirectory, string fileName, int x, int y, IntPtr window,
        bool drawHighlight, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var frame = CaptureWindowFrame(x, y, window);
        return SaveFrame(frame, sessionDirectory, fileName, drawHighlight);
    }

    private Frame CaptureWindowFrame(int x, int y, IntPtr window)
    {
        var bounds = window == IntPtr.Zero
            ? _windowBoundsService.GetForegroundWindowBounds()
            : _windowBoundsService.GetWindowBounds(window);
        return new Frame(Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom),
            x, y, ScreenshotCaptureMode.FullVirtualDesktop, ScreenshotMode.ActiveWindow, ScreenshotMode.ActiveWindow, bounds.Source);
    }

    private ScreenshotCaptureResult CaptureFullDesktop(
        string sessionDirectory, string fileName, int x, int y, bool drawHighlight, CancellationToken cancellationToken)
    {
        return CaptureLegacy(sessionDirectory, fileName, x, y, ScreenshotCaptureMode.FullVirtualDesktop, drawHighlight, cancellationToken);
    }

    private ScreenshotCaptureResult CaptureLegacy(
        string sessionDirectory, string fileName, int x, int y, ScreenshotCaptureMode mode,
        bool drawHighlight, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var requested = mode == ScreenshotCaptureMode.MonitorContainingClick ? ScreenshotMode.ActiveMonitor : ScreenshotMode.FullDesktop;
        using var frame = CaptureScreenFrame(x, y, mode, requested);
        return SaveFrame(frame, sessionDirectory, fileName, drawHighlight);
    }

    private Frame CaptureScreenFrame(int x, int y, ScreenshotCaptureMode mode, ScreenshotMode requested, string? error = null)
    {
        var actual = mode == ScreenshotCaptureMode.MonitorContainingClick ? ScreenshotMode.ActiveMonitor : ScreenshotMode.FullDesktop;
        var bounds = actual == ScreenshotMode.ActiveMonitor
            ? GetCaptureBounds(mode, _monitorService.GetMonitorFromPoint(x, y))
            : SystemInformation.VirtualScreen;
        return new Frame(bounds, x, y, mode, requested, actual,
            actual == ScreenshotMode.ActiveMonitor ? "MonitorContainingClick" : "VirtualScreen", error);
    }

    public ScreenshotCaptureResult SaveFrame(Frame frame, string sessionDirectory, string fileName, bool drawHighlight)
    {
        Directory.CreateDirectory(sessionDirectory);
        var bounds = frame.Bounds;
        var x = frame.X - bounds.Left;
        var y = frame.Y - bounds.Top;
        var inside = bounds.Contains(frame.X, frame.Y);
        if (drawHighlight && inside)
        {
            using var graphics = Graphics.FromImage(frame.Bitmap);
            DrawClickHighlight(graphics, x, y);
        }

        var file = Path.Combine(sessionDirectory, fileName);
        frame.Bitmap.Save(file, ImageFormat.Png);
        return new ScreenshotCaptureResult
        {
            FilePath = file,
            CaptureMode = frame.CaptureMode,
            Monitor = _monitorService.GetMonitorFromPoint(frame.X, frame.Y),
            CaptureLeft = bounds.Left,
            CaptureTop = bounds.Top,
            CaptureRight = bounds.Right,
            CaptureBottom = bounds.Bottom,
            LocalClickX = x,
            LocalClickY = y,
            ScreenshotWidth = bounds.Width,
            ScreenshotHeight = bounds.Height,
            RequestedScreenshotMode = frame.RequestedMode,
            ActualScreenshotMode = frame.ActualMode,
            UsedScreenshotFallback = frame.Error is not null,
            ScreenshotError = frame.Error,
            CapturedBounds = new ScreenBounds(bounds.Left, bounds.Top, bounds.Width, bounds.Height),
            GlobalClickX = frame.X,
            GlobalClickY = frame.Y,
            HighlightX = drawHighlight ? x : null,
            HighlightY = drawHighlight ? y : null,
            HighlightWasInsideCapturedBounds = drawHighlight && inside,
            BoundsSource = frame.BoundsSource
        };
    }

    public sealed class Frame : IDisposable
    {
        internal Frame(Rectangle bounds, int x, int y, ScreenshotCaptureMode captureMode,
            ScreenshotMode requestedMode, ScreenshotMode actualMode, string boundsSource, string? error = null)
        {
            Bounds = bounds;
            X = x;
            Y = y;
            CaptureMode = captureMode;
            RequestedMode = requestedMode;
            ActualMode = actualMode;
            BoundsSource = boundsSource;
            Error = error;

            Bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppRgb);
            try
            {
                using var graphics = Graphics.FromImage(Bitmap);
                graphics.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);
            }
            catch
            {
                Bitmap.Dispose();
                throw;
            }
        }

        internal Rectangle Bounds { get; }
        internal int X { get; }
        internal int Y { get; }
        internal ScreenshotCaptureMode CaptureMode { get; }
        internal ScreenshotMode RequestedMode { get; }
        internal ScreenshotMode ActualMode { get; }
        internal string BoundsSource { get; }
        internal string? Error { get; }
        internal Bitmap Bitmap { get; }

        public void Dispose() => Bitmap.Dispose();
    }

    private static Rectangle GetCaptureBounds(ScreenshotCaptureMode captureMode, DisplayMonitorInfo monitor)
    {
        if (captureMode == ScreenshotCaptureMode.FullVirtualDesktop)
        {
            return SystemInformation.VirtualScreen;
        }

        return Rectangle.FromLTRB(monitor.BoundsLeft, monitor.BoundsTop, monitor.BoundsRight, monitor.BoundsBottom);
    }

    private static void DrawClickHighlight(Graphics graphics, int x, int y)
    {
        const int radius = 22;
        using var pen = new Pen(Color.FromArgb(230, 220, 30, 30), 5);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        graphics.DrawEllipse(pen, x - radius, y - radius, radius * 2, radius * 2);
    }
}
