using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

partial class Luma
{
    int brightnessDelta;

    void HotkeyPressed(int direction)
    {
        if (editing || installing || trial != 0 || !preferences.KeysEnabled) return;
        ChangeBy(direction * preferences.Step);
    }

    void ChangeBy(int step)
    {
        if (editing || installing || closing || changingMode || trial != 0 || step == 0) return;
        if (beforeIdle >= 0)
        {
            int target = Math.Max(0, Math.Min(100, beforeIdle + step));
            Queue(Panel.Brightness, target);
            showIndicator = true;
            return;
        }
        ClearManual();
        PauseSchedule();
        showIndicator = true;
        if (pending.ContainsKey(Panel.Brightness))
        {
            Queue(Panel.Brightness, Math.Max(0, Math.Min(100, pending[Panel.Brightness] + step)));
            return;
        }
        brightnessDelta = Math.Max(-100, Math.Min(100, brightnessDelta + step));
        if (!timer.IsEnabled) timer.Start();
    }

    // The panel may have been changed with its joystick, or never opened since login.
    async Task ResolveBrightness()
    {
        int change = brightnessDelta;
        brightnessDelta = 0;
        int current = await Task.Run(() =>
        {
            using (var panel = new Panel(selectedMonitor)) return Read(panel, Panel.Brightness);
        });
        if (current < 0) throw new InvalidOperationException("Монитор не сообщил яркость.");
        if (pending.ContainsKey(Panel.Brightness)) return;
        int target = Math.Max(0, Math.Min(100, current + change + brightnessDelta));
        brightnessDelta = 0;
        if (current == target) Apply(Panel.Brightness, current);
        else pending[Panel.Brightness] = target;
    }
}

sealed class Hotkeys : IDisposable
{
    const int UpId = 101, DownId = 102, WmHotkey = 0x312;
    readonly HwndSource source;
    const int FirstProfile = 201;
    readonly Action<int> adjust, select;

    [DllImport("user32.dll")]
    static extern bool RegisterHotKey(IntPtr hwnd, int id, int modifiers, int key);
    [DllImport("user32.dll")]
    static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    public Hotkeys(Window window, Action<int> adjust, Action<int> select)
    {
        this.adjust = adjust;
        this.select = select;
        source = HwndSource.FromHwnd(new WindowInteropHelper(window).EnsureHandle());
        source.AddHook(Receive);
    }

    // Alt = 1, Control = 2, Shift = 4 in WPF and Win32.
    public static int Chord(int modifiers, int key) { return (modifiers << 16) | key; }

    public static bool Valid(int chord)
    {
        int mods = chord >> 16, key = chord & 0xffff;
        return mods > 0 && mods <= 7 && (mods & 3) != 0 &&
            ((key >= 0x21 && key <= 0x28) || (key >= 0x30 && key <= 0x39) ||
             (key >= 0x41 && key <= 0x5a) || (key >= 0x70 && key <= 0x7a) ||
             key == 0xbb || key == 0xbd || key == 0x6b || key == 0x6d);
    }

    public static string Describe(int chord)
    {
        int mods = chord >> 16, key = chord & 0xffff;
        string label;
        switch (key)
        {
            case 0x21: label = "PgUp"; break;
            case 0x22: label = "PgDn"; break;
            case 0xbb: label = "="; break;
            case 0xbd: label = "−"; break;
            case 0x6b: label = "Num +"; break;
            case 0x6d: label = "Num −"; break;
            default: label = key >= 48 && key <= 57 ? ((char)key).ToString() :
                KeyInterop.KeyFromVirtualKey(key).ToString(); break;
        }
        return ((mods & 2) != 0 ? "Ctrl+" : "") + ((mods & 1) != 0 ? "Alt+" : "") +
            ((mods & 4) != 0 ? "Shift+" : "") + label;
    }

    bool Bind(int id, int chord)
    {
        return Valid(chord) && RegisterHotKey(source.Handle, id, chord >> 16, chord & 0xffff);
    }

    public string Apply(Preferences p)
    {
        Clear();
        for (int i = 0; i < p.Profiles.Count; i++)
        {
            int chord = p.Profiles[i].Key;
            if (chord != 0 && !Bind(FirstProfile + i, chord))
            {
                Clear();
                return Describe(chord);
            }
        }
        if (!p.KeysEnabled) return null;
        if (!Bind(UpId, p.Brighter)) { Clear(); return Describe(p.Brighter); }
        if (!Bind(DownId, p.Dimmer))
        {
            Clear();
            return Describe(p.Dimmer);
        }
        return null;
    }

    IntPtr Receive(IntPtr hwnd, int message, IntPtr id, IntPtr data, ref bool handled)
    {
        if (message == WmHotkey && (id.ToInt32() == UpId || id.ToInt32() == DownId))
        {
            handled = true;
            adjust(id.ToInt32() == UpId ? 1 : -1);
        }
        else if (message == WmHotkey && id.ToInt32() >= FirstProfile && id.ToInt32() < FirstProfile + Profile.Limit)
        {
            handled = true;
            select(id.ToInt32() - FirstProfile);
        }
        return IntPtr.Zero;
    }

    public void Clear()
    {
        if (source.IsDisposed) return;
        UnregisterHotKey(source.Handle, UpId);
        UnregisterHotKey(source.Handle, DownId);
        for (int i = 0; i < Profile.Limit; i++) UnregisterHotKey(source.Handle, FirstProfile + i);
    }

    public void Dispose()
    {
        Clear();
        if (!source.IsDisposed) source.RemoveHook(Receive);
    }
}
