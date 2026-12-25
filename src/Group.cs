using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

partial class Luma
{
    sealed class Peer
    {
        public MonitorTarget Screen;
        public Preferences Options;
        public BrightnessFade Transition;
        public DateTime Start, Retry;
        public int Last = -1;
    }

    readonly Dictionary<string, Peer> peers = new Dictionary<string, Peer>();
    readonly DispatcherTimer groupTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
    DateTime scanAt, cursorSince;
    string cursorDevice;
    int groupLevel = -1;
    bool groupBusy, backgroundBusy, scanning, settingGroup;
    MonitorTarget[] attached = new MonitorTarget[0];

    internal static int OffsetLevel(int level, int bias)
    {
        return Math.Max(0, Math.Min(100, level + bias));
    }

    internal static bool MatchesGroup(int group, int other)
    {
        return group == 1 || group >= 2 && group == other;
    }

    void RenderGroup()
    {
        var s = preferences.Tools;
        ShowSection("GroupBar", s.Group > 0 && CurrentLook.Mode == 0);
        Get<TextBlock>("GroupName").Text = s.Group == 1 ? "Все экраны" : "Группа " + (s.Group-1);
        settingGroup = true;
        var slider = Get<Slider>("GroupLight");
        slider.Value = OffsetLevel((int)light.Value, -s.Offset);
        Get<TextBlock>("GroupPercent").Text = (int)slider.Value + "%";
        settingGroup = false;
    }

    void SetGroupLight()
    {
        groupLevel = settingGroup ? groupLevel : Value("GroupLight");
        Get<TextBlock>("GroupPercent").Text = Value("GroupLight") + "%";
        if (settingGroup || editing || preferences.Tools.Group == 0) return;
        groupTimer.Stop();
        groupTimer.Start();
    }

    void UpdatePeers(MonitorTarget[] devices)
    {
        attached = devices;
        var valid = devices.Where(x => !x.Mirrored).GroupBy(x => x.Id).Where(x => x.Count() == 1).Select(x => x.First()).ToList();
        foreach (var id in peers.Keys.Where(id => !valid.Any(x => x.Id == id)).ToList()) peers.Remove(id);
        foreach (var m in valid)
        {
            Peer peer;
            if (!peers.TryGetValue(m.Id, out peer))
            {
                Preferences options;
                try { options = m.Id == monitors.Id ? preferences : monitors.For(m.Id) ?? new Preferences(); }
                catch (Exception) { continue; }
                peers.Add(m.Id, peer = new Peer { Options = options });
            }
            peer.Screen = m;
        }
    }

    async void ScanPeers(DateTime now)
    {
        if (scanning || now < scanAt) return;
        scanning = true;
        scanAt = now.AddSeconds(60);
        try { UpdatePeers(await Task.Run(() => Panel.Devices())); }
        catch (Exception) { scanAt = now.AddSeconds(10); }
        finally { scanning = false; }
    }

    async void SendGroup()
    {
        if (closing || installing || editing || trial != 0 || preferences.Tools.Group == 0)
        {
            groupLevel = -1;
            groupTimer.Stop();
            return;
        }
        if (groupBusy || backgroundBusy || busy || changingScreen || pending.Count != 0 || brightnessDelta != 0) return;
        groupTimer.Stop();
        groupBusy = busy = true;
        int level = groupLevel;
        groupLevel = -1;
        try
        {
            UpdatePeers(await Task.Run(() => Panel.Devices()));
            var targets = peers.Values.Where(p => MatchesGroup(preferences.Tools.Group,p.Options.Tools.Group)).ToArray();
            int applied = 0;
            foreach (var peer in targets)
            {
                try
                {
                    int target = OffsetLevel(level, peer.Options.Tools.Offset);
                    int actual = await Task.Run(() =>
                    {
                        using (var panel = new Panel(peer.Screen))
                        {
                            int current = Read(panel, Panel.Brightness);
                            if (current < 0) throw new InvalidOperationException();
                            return current == panel.Expected(Panel.Brightness,target) ? current :
                                WriteChecked(panel,Panel.Brightness,target);
                        }
                    });
                    if (peer.Screen.Id == monitors.Id)
                    {
                        ClearManual();
                        PauseSchedule();
                        Apply(Panel.Brightness, actual);
                    }
                    else if (peer.Options.Plan.Enabled)
                    {
                        pauses[peer.Screen.Id] = peer.Options.Plan.Next(DateTime.Now);
                        peer.Transition = null;
                    }
                    applied++;
                }
                catch (Exception) { LogEvent("Нет ответа · " + peer.Screen.Model); }
            }
            Status("Яркость группы · " + applied + " из " + targets.Length, applied == targets.Length && applied > 0 ?
                null : "Проверьте DDC/CI на недоступных экранах.");
        }
        catch (Exception) { Status("Ошибка группы", "Не удалось обновить список экранов."); }
        finally { busy = groupBusy = false; }
    }

    static void BackgroundStep(Peer p, DateTime now)
    {
        var plan = p.Options.Plan;
        var start = plan.Start(now);
        int target = p.Transition == null ? -1 : p.Transition.Value(now);
        if (p.Transition != null && p.Start == start && p.Last == target) return;
        using (var panel = new Panel(p.Screen))
        {
            if (p.Transition == null || p.Start != start)
            {
                int mode = plan.Current(now).Color;
                if (p.Screen.Extended && mode != 0 && Read(panel, Panel.ColorPreset) != mode)
                    WriteChecked(panel,Panel.ColorPreset,mode);
                int current = Read(panel,Panel.Brightness);
                if (current < 0) throw new InvalidOperationException();
                p.Last = current;
                p.Start = start;
                p.Transition = new BrightnessFade(plan, now, current);
                target = p.Transition.Value(now);
            }
            if (p.Last != target) WriteChecked(panel,Panel.Brightness,target);
            p.Last = target;
        }
    }

    async void RunBackground(DateTime now)
    {
        if (busy || backgroundBusy || changingScreen || groupBusy || groupTimer.IsEnabled || trial != 0) return;
        var due = peers.Values.Where(p => p.Screen.Id != monitors.Id && !scenePeers.ContainsKey(p.Screen.Id) && p.Options.Tools.Background &&
            p.Options.Plan.Enabled && p.Retry <= now && (!pauses.ContainsKey(p.Screen.Id) || pauses[p.Screen.Id] <= now) &&
            (p.Transition == null || p.Start != p.Options.Plan.Start(now) || p.Last != p.Transition.Value(now))).ToArray();
        if (due.Length == 0) return;
        backgroundBusy = true;
        try
        {
            foreach (var peer in due)
            {
                if (closing || installing || changingScreen || !peers.ContainsValue(peer)) break;
                try { await Task.Run(() => BackgroundStep(peer, now)); }
                catch (Exception)
                {
                    peer.Retry = now.AddMinutes(1);
                    peer.Transition = null;
                    LogEvent("Расписание · нет ответа " + peer.Screen.Model);
                }
            }
        }
        finally { backgroundBusy = false; }
    }

    void FollowCursor(DateTime now)
    {
        if (!preferences.Tools.Follow || attached.Length < 2 || ModeBusy() || changingScreen || temporary != null ||
            groupTimer.IsEnabled || ringWindow != null || win.IsMouseOver || win.IsActive || trayMenu != null && trayMenu.Visible) return;
        var device = Forms.Screen.FromPoint(Forms.Cursor.Position).DeviceName;
        if (device != cursorDevice) { cursorDevice = device; cursorSince = now; return; }
        if ((now-cursorSince).TotalSeconds < 2) return;
        var next = attached.FirstOrDefault(x => x.Device == device && !x.Mirrored && x.Id != monitors.Id);
        if (next != null) { cursorSince = now; SelectMonitor(next); }
    }

    void Identify()
    {
        foreach (var device in Panel.Devices().Where(x => !x.Mirrored))
        {
            var screen = Forms.Screen.AllScreens.FirstOrDefault(x => x.DeviceName == device.Device);
            if (screen == null) continue;
            var area = WorkArea(screen);
            var label = new TextBlock { Text = device.Number + "   " + monitors.Title(device), FontSize = 24,
                FontWeight = FontWeights.SemiBold, Foreground = Paint("#F6F7FC"), Margin = new Thickness(22,16,22,16) };
            var window = Floating(new Border { Background = Paint("#191D26"), CornerRadius = new CornerRadius(14), Child = label });
            window.SizeToContent = SizeToContent.WidthAndHeight;
            window.Left = area.Left + 36;
            window.Top = area.Top + 36;
            window.Show();
            CloseLabel(window);
        }
    }

    static async void CloseLabel(Window window)
    {
        await Task.Delay(3000);
        if (window.IsVisible) window.Close();
    }
}
