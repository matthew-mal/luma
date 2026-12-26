using System;
using System.Drawing;
using FontStyle = System.Drawing.FontStyle;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

partial class Luma
{
    Forms.ContextMenuStrip trayMenu;
    Drawing.Icon originalIcon, generatedIcon;
    string iconKey;
    readonly DispatcherTimer singleClick = new DispatcherTimer();

    void SetupTray(Forms.ContextMenuStrip menu)
    {
        trayMenu = menu;
        SetupScreenTray(menu);
        SetupSmartMenu(menu);
        menu.Items.Add("Быстрые команды",null,delegate { OpenCommands(); });
        menu.Items.Add("Круговое меню", null, delegate { OpenRing(false); });
        menu.Items.Add("Снять затемнение", null, delegate { Emergency(); });
        var stopRemote=menu.Items.Add("Выключить пульт",null,delegate { StopPhone(); if (editing && activeTab=="Mobile") ShowPhone(); });
        menu.Opening+=delegate { stopRemote.Visible=remote!=null; };
        originalIcon = tray.Icon;
        var modes = new Forms.ToolStripMenuItem("Вид панели");
        for (int i = 0; i < Appearance.Modes.Length; i++)
        {
            int n = i;
            modes.DropDownItems.Add(Appearance.Modes[i], null, delegate { SetMode(n); });
        }
        modes.DropDownOpening += delegate
        {
            for (int i = 0; i < modes.DropDownItems.Count; i++)
                ((Forms.ToolStripMenuItem)modes.DropDownItems[i]).Checked = preferences.Look.Mode == i;
        };
        menu.Items.Add(modes);
        var endTimer = menu.Items.Add("Завершить временный профиль", null, delegate { if (hold != null) DismissRule(); });
        menu.Opening += delegate { endTimer.Visible = hold != null; };
        menu.Items.Add("Ночной режим", null, delegate { ChangeTemporary(null, !nightOn); });
        menu.Items.Add(new Forms.ToolStripSeparator());
        singleClick.Interval = TimeSpan.FromMilliseconds(Forms.SystemInformation.DoubleClickTime);
        singleClick.Tick += delegate { singleClick.Stop(); TrayAction(preferences.Look.Bindings[0], 1); };
        DateTime nextHoverRead = DateTime.MinValue;
        tray.MouseMove += delegate
        {
            if (!win.IsVisible && !ModeBusy() && rates == null && DateTime.UtcNow >= nextHoverRead)
            {
                nextHoverRead = DateTime.UtcNow.AddSeconds(15);
                Refresh();
            }
        };
        tray.MouseClick += (s,e) =>
        {
            var actions = preferences.Look.Bindings;
            if (e.Button == Forms.MouseButtons.Left)
            {
                if (actions[3] == 10) TrayAction(actions[0], 1);
                else { singleClick.Stop(); singleClick.Start(); }
            }
            else if (e.Button == Forms.MouseButtons.Middle) TrayAction(actions[2], 1);
            else if (e.Button == Forms.MouseButtons.Right)
                TrayAction((Forms.Control.ModifierKeys & Forms.Keys.Shift) != 0 ? 1 : actions[1], 1);
        };
        tray.MouseDoubleClick += (s,e) =>
        {
            if (e.Button != Forms.MouseButtons.Left || preferences.Look.Bindings[3] == 10) return;
            singleClick.Stop();
            TrayAction(preferences.Look.Bindings[3], 1);
        };
    }

    void RenderActions()
    {
        var list = Get<StackPanel>("Actions");
        list.Children.Clear();
        for (int i = 0; i < Appearance.Gestures.Length; i++)
        {
            int index = i;
            var grid = new Grid { Margin = new Thickness(0,2,0,2) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(138) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.Children.Add(new TextBlock { Text = Appearance.Gestures[i], VerticalAlignment = VerticalAlignment.Center });
            var button = new Button { Content = Appearance.Actions[lookDraft.Bindings[i]] + "   ▾", FontSize = 13 };
            Grid.SetColumn(button, 1);
            grid.Children.Add(button);
            button.Click += delegate
            {
                var menu = new ContextMenu { PlacementTarget = button,
                    Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
                for (int j = 0; j < Appearance.Actions.Length; j++)
                {
                    int action = j;
                    var item = new MenuItem { Header = Appearance.Actions[j], IsChecked = lookDraft.Bindings[index] == j };
                    item.Click += delegate
                    {
                        lookDraft.Bindings[index] = action;
                        button.Content = Appearance.Actions[action] + "   ▾";
                    };
                    menu.Items.Add(item);
                }
                menu.IsOpen = true;
            };
            list.Children.Add(grid);
        }
    }

    static int Gesture(Forms.Keys mods)
    {
        return (mods & Forms.Keys.Control) != 0 ? 5 : (mods & Forms.Keys.Shift) != 0 ? 6 : 4;
    }

    void TrayScroll(int steps)
    {
        TrayAction(preferences.Look.Bindings[Gesture(Forms.Control.ModifierKeys)], steps);
    }

    void TrayAction(int action, int steps)
    {
        if (action == 1) { trayMenu.Show(Forms.Cursor.Position); return; }
        if (editing) { settings.Activate(); return; }
        if (installing || closing || trial != 0) return;
        switch (action)
        {
            case 0: ToggleTray(); break;
            case 2: ChangeTemporary(null, !nightOn); break;
            case 3: SetMode(preferences.Look.Mode == 1 ? 0 : 1); break;
            case 4: Reopen(); ToggleSettings(); break;
            case 5:
                int count = preferences.Profiles.Count;
                if (count == 0) { Reopen(); ToggleSettings(); if (editing) OpenTab("Profile"); break; }
                if (ModeBusy()) return;
                int start = preferences.Profiles.FindIndex(p => p == manualProfile);
                if (start < 0 && activeOverride != null)
                    start = preferences.Profiles.FindIndex(p => p.Name == activeOverride.Name);
                if (start < 0) start = steps > 0 ? -1 : 0;
                int profileCursor = ((start + steps) % count + count) % count;
                ApplyProfile(profileCursor);
                break;
            case 6: ChangeBy(steps * preferences.WheelStep); break;
            case 7: ChangeBy(steps * Math.Max(10, preferences.WheelStep * 2)); break;
            case 8: TogglePin(); break;
            case 9: SetMode(preferences.Look.Mode == 2 ? 0 : 2); break;
        }
    }

    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr handle);

    static Drawing.Icon DrawIcon(int style, int level, string name, bool onLight)
    {
        using (var bitmap = new Bitmap(32,32))
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            if (style == 2)
            {
                double n = Math.Max(0,level)/100.0;
                float r = (float)(4 + n * 5);
                using (var pen = new Pen(onLight ? Color.DarkOrange : Color.Gold, 2.4f))
                {
                    g.FillEllipse(pen.Brush,16-r,16-r,2*r,2*r);
                    for (int i = 0; i < 8; i++)
                    {
                        double a = i * Math.PI / 4;
                        float x = (float)Math.Cos(a), y = (float)Math.Sin(a);
                        g.DrawLine(pen,16+(r+2)*x,16+(r+2)*y,16+15*x,16+15*y);
                    }
                }
            }
            else
            {
                string text = style == 4 ? "\uE708" : style == 3 ?
                    (string.IsNullOrEmpty(name) ? "L" : System.Globalization.StringInfo.GetNextTextElement(name).ToUpperInvariant()) :
                    level < 0 ? "–" : level.ToString();
                if (style == 3) g.FillEllipse(Brushes.LightSteelBlue,0,0,32,32);
                using (var font = new Font(style == 4 ? "Segoe MDL2 Assets" : "Segoe UI",
                    style == 4 ? 28 : text.Length > 2 ? 16 : 23, style == 4 ? FontStyle.Regular : FontStyle.Bold, GraphicsUnit.Pixel))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center,
                    FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip })
                    g.DrawString(text, font, style == 3 || onLight ? Brushes.Black : Brushes.White, new RectangleF(-2,-1,36,32), sf);
            }
            IntPtr handle = bitmap.GetHicon();
            try { return (Drawing.Icon)Drawing.Icon.FromHandle(handle).Clone(); }
            finally { DestroyIcon(handle); }
        }
    }

    void UpdateIcon()
    {
        if (tray == null || closing || light == null) return;
        var profile = activeOverride ?? manualProfile;
        var name = profile == null ? "" : profile.Name;
        var percent = Get<TextBlock>("LightValue").Text;
        int level = percent.EndsWith("%") ? (int)light.Value : -1;
        string summary = "Luma " + Releases.Installed.ToString(3) + " · " + percent;
        if (colors.ContainsKey(color)) summary += " · " + colors[color].Content;
        if (rates != null) summary += " · " + rates.Current + " Гц";
        if (selectedMonitor != null) summary += "\n" + ScreenName;
        if (name != "") summary += "\n" + name;
        if (available != null) summary += " · ↑ " + available.ToString(3);
        if (summary.Length > 63) summary = summary.Substring(0,62) + "…";
        if (tray.Text != summary) tray.Text = summary;
        if (originalIcon == null) return;
        int style = CurrentLook.Icon;
        if (style == 4 && !nightOn) style = 0;
        var key = style + ":" + (style == 3 ? name : style == 0 ? "" : level.ToString());
        if (key == iconKey) return;
        try
        {
            var next = style == 0 ? null : DrawIcon(style, level, name, TaskbarLight());
            tray.Icon = next ?? originalIcon;
            if (generatedIcon != null) generatedIcon.Dispose();
            generatedIcon = next;
            iconKey = key;
        }
        catch (Exception) { tray.Icon = originalIcon; }
    }

    static bool TaskbarLight()
    {
        try
        {
            return (int)Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "SystemUsesLightTheme", 0) == 1;
        }
        catch (Exception) { return false; }
    }

    void DisposeIcons()
    {
        singleClick.Stop();
        if (generatedIcon != null) generatedIcon.Dispose();
        if (originalIcon != null) originalIcon.Dispose();
    }
}
