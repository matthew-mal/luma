using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

partial class Luma
{
    readonly DispatcherTimer desktopTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
    DateTime reconnectAt = DateTime.MaxValue;
    int delay = 2, lastStatusMinute = -1;
    HwndSource desktop;
    TrayWheel wheel;

    void StartDesktop()
    {
        desktop = HwndSource.FromHwnd(new WindowInteropHelper(win).EnsureHandle());
        desktop.AddHook(DesktopEvent);
        desktopTimer.Tick += delegate { DesktopTick(DateTime.Now); };
        desktopTimer.Start();
        wheel = new TrayWheel(tray, () => preferences.Wheel && !editing && !installing && trial == 0,
            TrayScroll);
        if (!win.IsVisible) Refresh();
    }

    void StopDesktop()
    {
        desktopTimer.Stop();
        if (desktop != null && !desktop.IsDisposed) desktop.RemoveHook(DesktopEvent);
        if (wheel != null) wheel.Dispose();
        if (indicator != null) indicator.Close();
    }

    IntPtr DesktopEvent(IntPtr hwnd, int message, IntPtr param, IntPtr data, ref bool handled)
    {
        if (message == 0x1a || message == 0x31a)
        {
            iconKey = null;
            nextThemeCheck = DateTime.MinValue;
            win.Dispatcher.BeginInvoke(new Action(delegate { WatchSystemTheme(); UpdateIcon(); ApplyGlass(); }));
        }
        // Resume, display mode change or a change to the device tree. Wait for the driver.
        if (message == 0x218 && (param.ToInt32() == 18 || param.ToInt32() == 7) ||
            message == 0x7e || message == 0x219 && param.ToInt32() == 7)
        {
            peers.Clear();
            attached = new MonitorTarget[0];
            scanAt = DateTime.MinValue;
            delay = 2;
            reconnectAt = DateTime.Now.AddSeconds(delay);
            lastTick = DateTime.MinValue;
        }
        return IntPtr.Zero;
    }

    void ScheduleReconnect()
    {
        if (reconnectAt != DateTime.MaxValue) return;
        reconnectAt = DateTime.Now.AddSeconds(delay);
        delay = Math.Min(60, delay * 2);
    }

    void ConnectionReady()
    {
        if (reconnectAt != DateTime.MaxValue || retryAt != DateTime.MinValue)
        {
            lastTick = retryAt = DateTime.MinValue;
            ShowScheduleState(DateTime.Now);
        }
        reconnectAt = DateTime.MaxValue;
        delay = 2;
    }

    void DesktopTick(DateTime now)
    {
        WatchSystemTheme();
        StudioTick(now);
        if (!Suspended) CheckIdle(now);
        PollHold(now);
        if (!Suspended) CheckRules(now);
        if (hold != null || now.Minute != lastStatusMinute)
        {
            lastStatusMinute = now.Minute;
            ShowScheduleState(now);
        }
        if (editing && activeTab == "Schedule") MarkTime();
        if (now < reconnectAt || installing || trial != 0 || busy || brightnessDelta != 0 ||
            pending.Count > 0 || light.IsMouseCaptureWithin) return;
        reconnectAt = DateTime.MaxValue;
        Refresh();
    }
}

// NotifyIcon has MouseMove but no wheel event. Listen only for the duration of a hover.
// Verify the shell's bounds again before handling a notch, including in the overflow flyout.
sealed class TrayWheel : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct Identity { public int size; public IntPtr window; public int id; public Guid guid; }
    [StructLayout(LayoutKind.Sequential)]
    struct Bounds { public int left, top, right, bottom; }
    [StructLayout(LayoutKind.Sequential)]
    struct Point { public int x, y; }
    delegate IntPtr MouseProc(int code, IntPtr message, IntPtr data);
    [DllImport("shell32.dll")] static extern int Shell_NotifyIconGetRect(ref Identity icon, out Bounds rect);
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int type, MouseProc callback, IntPtr module, int thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr handle);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr handle, int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point pt);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Point point);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);

    readonly Forms.NotifyIcon icon;
    readonly Action<int> adjust;
    readonly Func<bool> enabled;
    readonly MouseProc callback;
    readonly DispatcherTimer leave = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(175) };
    Identity identity;
    IntPtr hook, surface;
    int remainder;

    public TrayWheel(Forms.NotifyIcon icon, Func<bool> enabled, Action<int> adjust)
    {
        this.icon = icon;
        this.adjust = adjust;
        this.enabled = enabled;
        callback = Receive;
        // The .NET Framework 4.8 wrapper does not publicly expose its native identity.
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var id = typeof(Forms.NotifyIcon).GetField("id", flags);
        var window = typeof(Forms.NotifyIcon).GetField("window", flags);
        if (id == null || window == null) return;
        var host = window.GetValue(icon) as Forms.NativeWindow;
        if (host == null || host.Handle == IntPtr.Zero) return;
        identity = new Identity { size = Marshal.SizeOf(typeof(Identity)), window = host.Handle, id = (int)id.GetValue(icon) };
        icon.MouseMove += Enter;
        leave.Tick += delegate
        {
            Point pt;
            if (!enabled() || !GetCursorPos(out pt) || !OverIcon(pt)) Stop();
        };
    }

    public bool TryCenter(out System.Drawing.Point center)
    {
        Bounds r;
        center = new System.Drawing.Point();
        if (identity.window == IntPtr.Zero || Shell_NotifyIconGetRect(ref identity, out r) != 0) return false;
        center = new System.Drawing.Point((r.left + r.right) / 2, (r.top + r.bottom) / 2);
        return true;
    }

    bool OverIcon(Point pt)
    {
        Bounds r;
        return Shell_NotifyIconGetRect(ref identity, out r) == 0 &&
            pt.x >= r.left && pt.x < r.right && pt.y >= r.top && pt.y < r.bottom &&
            surface != IntPtr.Zero && WindowFromPoint(pt) == surface;
    }

    void Enter(object sender, Forms.MouseEventArgs e)
    {
        Point pt;
        if (hook != IntPtr.Zero || !enabled() || !GetCursorPos(out pt)) return;
        surface = WindowFromPoint(pt);
        if (!OverIcon(pt)) return;
        hook = SetWindowsHookEx(14, callback, GetModuleHandle(null), 0);
        if (hook != IntPtr.Zero) leave.Start();
    }

    internal static int Steps(ref int rest, int delta)
    {
        int total = rest + delta;
        rest = total % 120;
        return total / 120;
    }

    IntPtr Receive(int code, IntPtr message, IntPtr data)
    {
        if (code >= 0 && message.ToInt32() == 0x20a && enabled() &&
            OverIcon(new Point { x = Marshal.ReadInt32(data), y = Marshal.ReadInt32(data, 4) }))
        {
            int steps = Steps(ref remainder, Marshal.ReadInt16(data, 10));
            if (steps != 0) leave.Dispatcher.BeginInvoke(new Action(() => { if (enabled()) adjust(steps); }));
            return new IntPtr(1);
        }
        return CallNextHookEx(hook, code, message, data);
    }

    void Stop()
    {
        leave.Stop();
        if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
        hook = IntPtr.Zero;
        remainder = 0;
    }

    public void Dispose()
    {
        icon.MouseMove -= Enter;
        Stop();
    }
}
