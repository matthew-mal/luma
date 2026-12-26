using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Forms = System.Windows.Forms;

partial class Luma
{
    [DllImport("user32.dll", EntryPoint="GetWindowLongW")] static extern int ReadStyle(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint="SetWindowLongW")] static extern int WriteStyle(IntPtr hwnd, int index, int style);
    readonly Dictionary<string,Window> shades = new Dictionary<string,Window>();
    readonly Dictionary<string,bool> shadeOverride = new Dictionary<string,bool>();
    bool shadeSuspended;

    static Window Floating(UIElement content)
    {
        var window = new Window { WindowStyle = WindowStyle.None, ShowInTaskbar = false, Topmost = true,
            ShowActivated = false, Focusable = false, IsHitTestVisible = false, ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true, Background = Brushes.Transparent, Content = content };
        window.SourceInitialized += delegate
        {
            var handle = new WindowInteropHelper(window).Handle;
            const int flags = 0x20 | 0x08000000 | 0x80; // transparent, no activate, tool window
            WriteStyle(handle, -20, ReadStyle(handle, -20) | flags);
        };
        return window;
    }

    void Emergency()
    {
        mobileShade=-1;
        shadeSuspended = true;
        shadeOverride.Clear();
        foreach (var window in shades.Values) window.Close();
        shades.Clear();
        if (editing) Notice("Затемнение снято со всех экранов.");
    }

    int ShadeAmount(Peer peer, DateTime now)
    {
        if (Suspended || shadeSuspended || trial != 0 || installing || closing || keys == null || !keys.RescueBound) return 0;
        if(mobileShade>=0 && peer.Screen.Id==monitors.Id)return mobileShade;
        if (LiveScene!=null && LiveScene.Shade>=0 && (peer.Screen.Id==monitors.Id || LiveScene.All && scenePeers.ContainsKey(peer.Screen.Id)))
            return LiveScene.Shade;
        bool manual;
        var s = peer.Options.Tools;
        if (shadeOverride.TryGetValue(peer.Screen.Id, out manual)) return manual ? s.Shade : 0;
        return s.Darkness(now, peer.Screen.Id == monitors.Id && nightOn);
    }

    void ToggleDark()
    {
        if (selectedMonitor == null || keys == null || !keys.RescueBound) return;
        mobileShade=-1;
        shadeSuspended = false;
        shadeOverride[selectedMonitor.Id] = !shades.ContainsKey(selectedMonitor.Id);
        DrawShades(DateTime.Now);
    }

    void DrawShades(DateTime now)
    {
        try
        {
            foreach (var id in shades.Keys.Where(x => !peers.ContainsKey(x)).ToArray())
            {
                shades[id].Close();
                shades.Remove(id);
            }
            foreach (var peer in peers.Values)
            {
                string id = peer.Screen.Id;
                int value = ShadeAmount(peer,now);
                Window window;
                shades.TryGetValue(id,out window);
                var screen = value == 0 ? null : Forms.Screen.AllScreens.FirstOrDefault(x => x.DeviceName == peer.Screen.Device);
                if (screen == null)
                {
                    if (window != null)
                    {
                        shades.Remove(id);
                        if (!CurrentLook.Animate || installing || closing || trial != 0) window.Close();
                        else
                        {
                            var hide = new DoubleAnimation(0,TimeSpan.FromMilliseconds(240));
                            hide.Completed += delegate { window.Close(); };
                            window.BeginAnimation(UIElement.OpacityProperty,hide);
                        }
                    }
                    continue;
                }
                var source = PresentationSource.FromVisual(win);
                if (source == null || source.CompositionTarget == null) continue;
                var transform = source.CompositionTarget.TransformFromDevice;
                var bounds = screen.Bounds;
                var area = new Rect(transform.Transform(new Point(bounds.Left,bounds.Top)),
                    transform.Transform(new Point(bounds.Right,bounds.Bottom)));
                if (window == null)
                {
                    window = Floating(null);
                    window.Background = Brushes.Black;
                    window.Opacity = 0;
                    shades.Add(id,window);
                }
                window.Left = area.Left;
                window.Top = area.Top;
                window.Width = area.Width;
                window.Height = area.Height;
                if (!window.IsVisible) window.Show();
                if (object.Equals(window.Tag,value)) continue;
                window.Tag = value;
                window.BeginAnimation(UIElement.OpacityProperty,
                    new DoubleAnimation(window.Opacity,value/100.0,TimeSpan.FromMilliseconds(CurrentLook.Animate ? 300 : 0)));
            }
        }
        catch (Exception) { Emergency(); LogEvent("Затемнение отключено из-за ошибки окна"); }
    }
}
