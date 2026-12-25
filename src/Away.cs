using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

partial class Luma
{
    [StructLayout(LayoutKind.Sequential)]
    struct LastInput { public uint Size, Tick; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput input);

    static uint InactiveSeconds()
    {
        var input = new LastInput { Size = (uint)Marshal.SizeOf(typeof(LastInput)) };
        if (!GetLastInputInfo(ref input)) return 0;
        int ms = unchecked(Environment.TickCount - (int)input.Tick);
        return (uint)Math.Max(ms, 0) / 1000;
    }

    int beforeIdle = -1, lastDim;
    DateTime dimStart, retryDim;
    bool dimChecking;

    void LoadIdle(Comfort o)
    {
        Get<CheckBox>("IdleOn").IsChecked = o.Idle;
        Get<CheckBox>("ProtectFull").IsChecked = o.ProtectFull;
        Get<Slider>("IdleMinutes").Value = o.Minutes;
        Get<Slider>("IdleLevel").Value = o.Minimum;
        Get<Slider>("IdleSeconds").Value = o.Seconds;
        Get<TextBox>("KeepBright").Text = o.KeepBright;
    }

    bool ReadIdle(Comfort o)
    {
        o.Idle = Get<CheckBox>("IdleOn").IsChecked == true;
        o.ProtectFull = Get<CheckBox>("ProtectFull").IsChecked == true;
        o.Minutes = (int)Get<Slider>("IdleMinutes").Value;
        o.Minimum = (int)Get<Slider>("IdleLevel").Value;
        o.Seconds = (int)Get<Slider>("IdleSeconds").Value;
        try { o.KeepBright = Comfort.Names(Get<TextBox>("KeepBright").Text); }
        catch (ArgumentException e) { OpenTab("Idle"); Notice(e.Message); return false; }
        return true;
    }

    static bool ShouldDim(Comfort o, uint seconds, bool full, AppObservation apps)
    {
        return o.Idle && seconds >= o.Minutes * 60 && !(o.ProtectFull && full) &&
            (o.KeepBright == "" || apps != null && !apps.Running.Any(name => Comfort.Contains(o.KeepBright, name)));
    }

    async void CheckIdle(DateTime now)
    {
        var o = preferences.Extra;
        if ((!o.Idle && beforeIdle < 0) || dimChecking || closing || installing || trial != 0 ||
            busy || pending.Count != 0 || brightnessDelta != 0 || light.IsMouseCaptureWithin || now < retryDim) return;
        dimChecking = true;
        try
        {
            AppObservation apps = null;
            if (o.KeepBright != "" && InactiveSeconds() >= o.Minutes * 60)
                apps = await Task.Run(() => AppObservation.Read());
            if (o != preferences.Extra || closing || installing || busy || trial != 0 ||
                light.IsMouseCaptureWithin || pending.Count > 0 || brightnessDelta != 0) return;
            bool dim = !editing && !MovieActive && ShouldDim(o, InactiveSeconds(), o.ProtectFull && AppObservation.IsFull(), apps);
            if (!dim && beforeIdle < 0) return;
            busy = true;
            try
            {
                if (!dim) { await RestoreIdle(); return; }
                if (beforeIdle < 0)
                {
                    int level = await ReadScheduled();
                    if (level < 0) throw new InvalidOperationException();
                    if (level <= o.Minimum) { retryDim = now.AddSeconds(10); return; }
                    if (InactiveSeconds() < o.Minutes * 60 || pending.Count > 0 || closing) return;
                    beforeIdle = lastDim = level;
                    dimStart = now;
                    LogEvent("Бездействие · затемнение");
                    ShowScheduleState(now);
                }
                int target = Schedule.Interpolate(beforeIdle, o.Minimum, dimStart, dimStart.AddSeconds(o.Seconds), now);
                if (target != lastDim)
                {
                    if (await WriteScheduled(target) != target) throw new InvalidOperationException();
                    lastDim = target;
                    Apply(Panel.Brightness, target);
                }
            }
            finally { busy = false; }
        }
        catch (Exception)
        {
            retryDim = now.AddSeconds(5);
            LogEvent("Сбой затемнения или возврата яркости");
            ScheduleReconnect();
        }
        finally { dimChecking = false; }
    }

    async Task RestoreIdle()
    {
        if (beforeIdle < 0) return;
        int level = beforeIdle;
        if (await WriteScheduled(level) != level)
            throw new InvalidOperationException("Не удалось вернуть яркость.");
        Apply(Panel.Brightness, level);
        CancelIdle();
        LogEvent("Яркость восстановлена");
    }

    void CancelIdle()
    {
        beforeIdle = -1;
        lastTick = DateTime.MinValue;
        fade = null;
        ShowScheduleState(DateTime.Now);
    }

    async void Processes(FrameworkElement anchor, Action<string> select)
    {
        try
        {
            var apps = await Task.Run(() => AppObservation.Read());
            if (!anchor.IsVisible) return;
            var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom, MaxHeight = 380 };
            foreach (string app in apps.Running.OrderBy(x => x))
            {
                if (app.Equals("Luma", StringComparison.OrdinalIgnoreCase)) continue;
                var entry = new MenuItem { Header = new TextBlock { Text = app + ".exe" } };
                entry.Click += delegate { select(app); };
                menu.Items.Add(entry);
            }
            menu.IsOpen = true;
        }
        catch (Exception) { Notice("Список приложений недоступен."); }
    }
}
