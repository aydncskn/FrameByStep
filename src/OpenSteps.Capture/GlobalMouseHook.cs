using System.Runtime.InteropServices;
using System.Windows.Threading;
using OpenSteps.Core.Models;

namespace OpenSteps.Capture;

public sealed class GlobalMouseHook : IDisposable
{
    private readonly TimeSpan _doubleClickTime;
    private readonly int _doubleClickWidth;
    private readonly int _doubleClickHeight;
    private readonly Func<int, int, PointerSnapshot?> _capture;
    private readonly NativeMethods.LowLevelHookProc _callback;
    private readonly DispatcherTimer _pendingClickTimer;
    private ClickCapturedEventArgs? _pendingClick;
    private long _pendingClickTime;
    private IntPtr _hookHandle;

    public GlobalMouseHook(Func<int, int, PointerSnapshot?> capture)
    {
        _capture = capture;
        _callback = HookCallback;
        _doubleClickTime = TimeSpan.FromMilliseconds(NativeMethods.GetDoubleClickTime());
        _doubleClickWidth = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXDOUBLECLK);
        _doubleClickHeight = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYDOUBLECLK);
        _pendingClickTimer = new DispatcherTimer { Interval = _doubleClickTime };
        _pendingClickTimer.Tick += (_, _) => FlushPendingLeftClick();
    }

    public event EventHandler<ClickCapturedEventArgs>? ClickCaptured;

    public bool IsRunning => _hookHandle != IntPtr.Zero;

    public void Start()
    {
        if (IsRunning)
        {
            return;
        }

        _hookHandle = NativeMethods.SetWindowsHookEx(NativeMethods.WH_MOUSE_LL, _callback, IntPtr.Zero, 0);
        if (_hookHandle == IntPtr.Zero)
        {
            throw new InvalidOperationException("Unable to install the global mouse hook.");
        }
    }

    public void Stop()
    {
        _pendingClickTimer.Stop();
        _pendingClick?.Snapshot.Frame?.Dispose();
        _pendingClick = null;
        if (!IsRunning)
        {
            return;
        }
        NativeMethods.UnhookWindowsHookEx(_hookHandle);
        _hookHandle = IntPtr.Zero;
    }

    public void Dispose()
    {
        Stop();
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (nCode >= 0 && (wParam == NativeMethods.WM_LBUTTONDOWN || wParam == NativeMethods.WM_RBUTTONDOWN))
            {
                var data = Marshal.PtrToStructure<NativeMethods.MSLLHOOKSTRUCT>(lParam);
                RecordButtonDown(data.Pt.X, data.Pt.Y, wParam == NativeMethods.WM_RBUTTONDOWN, Environment.TickCount64);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
        }

        return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    internal void RecordButtonDown(int x, int y, bool rightClick, long timestamp)
    {
        if (_capture(x, y) is not { } snapshot)
        {
            return;
        }

        if (!rightClick && _pendingClick is { } pending
            && pending.Snapshot.Target.RootHwnd == snapshot.Target.RootHwnd
            && timestamp - _pendingClickTime <= _doubleClickTime.TotalMilliseconds
            && Math.Abs(x - pending.X) <= _doubleClickWidth / 2
            && Math.Abs(y - pending.Y) <= _doubleClickHeight / 2)
        {
            _pendingClickTimer.Stop();
            _pendingClick = null;
            snapshot.Frame?.Dispose();
            ClickCaptured?.Invoke(this, new ClickCapturedEventArgs(pending.Snapshot, StepActionType.DoubleClick,
                "Left", 2, "Second left click within the system double-click time and bounds."));
            return;
        }

        FlushPendingLeftClick();
        if (rightClick)
        {
            ClickCaptured?.Invoke(this, new ClickCapturedEventArgs(snapshot, StepActionType.RightClick, "Right"));
            return;
        }

        _pendingClick = new ClickCapturedEventArgs(snapshot);
        _pendingClickTime = timestamp;
        _pendingClickTimer.Start();
    }

    public void FlushPendingLeftClick()
    {
        _pendingClickTimer.Stop();
        var click = _pendingClick;
        _pendingClick = null;
        if (click is not null)
        {
            ClickCaptured?.Invoke(this, click);
        }
    }
}
