using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Interop;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Forms = System.Windows.Forms;

partial class Luma
{
    readonly Dictionary<int, FrameworkElement> blocks = new Dictionary<int, FrameworkElement>();
    double anchorX, anchorY;
    bool anchored;

    void SetupLayout()
    {
        string[] names = { "ActivityBlock", "LightBlock", "Presets", "ScheduleStatus", "ProfileBar", "ColorBlock", "RateBlock", "LanguageBlock" };
        for (int i = 0; i < names.Length; i++) blocks[Appearance.DefaultOrder[i]] = Get<FrameworkElement>(names[i]);
        var mini = Get<Slider>("MiniSlider");
        mini.ValueChanged += delegate { if (mini.Value != light.Value && !updating) light.Value = mini.Value; };
        Get<Grid>("Mini").PreviewMouseWheel += AdjustBrightness;
        Get<TextBlock>("MiniGrip").MouseLeftButtonDown += (s,e) =>
        {
            if (e.ClickCount >= 2) ToggleSettings();
            else DragPanel(s,e);
        };
        Get<Grid>("Mini").MouseRightButtonUp += delegate { ToggleSettings(); };
        On("ToneShort", delegate
        {
            var next = profileColors[(Array.IndexOf(profileColors, color) + 1) % profileColors.Length];
            Queue(Panel.ColorPreset, next == 0 ? 4 : next);
        });
        On("HzShort", () => TogglePicker(Picker.Frequency));
        LayoutPanel(preferences.Look, preferences.Hidden);
    }

    void UpdateCompact()
    {
        var tone = Get<Button>("ToneShort");
        tone.Content = colors.ContainsKey(color) ? colors[color].Content + "  ↻" : "Цвет";
        tone.IsEnabled = color >= 0;
        tone.ToolTip = "Следующий режим цвета";
        var hz = Get<Button>("HzShort");
        hz.Content = Get<Button>("Hz").Content;
        hz.IsEnabled = Get<Button>("Hz").IsEnabled;
    }

    void LayoutPanel(Appearance a, int hidden)
    {
        bool dock=a.Mode==3,mini=a.Mode==2, compact=a.Mode==1;
        RenderGroup();
        RenderDial();
        var root = Get<Border>("Surface");
        Get<StackPanel>("MainPage").SetValue(TextBlock.FontSizeProperty,(double)(editing && Value("FontLevel")>=12?Value("FontLevel"):preferences.Smart.Font));
        UpdatePercentTitle();
        root.Width = mini ? 294 : compact ? 342 : 372;
        root.Padding = mini ? new Thickness(16,12,16,12) : compact ? new Thickness(14) : new Thickness(19,15,19,14);
        win.Width = root.Width + 2 * root.Margin.Left;
        RenderDock(dock);
        ShowSection("Mini", mini);
        ShowSection("Header", !mini && !dock);
        ShowSection("Footer", !mini && !dock && (!compact || available != null));
        ShowSection("Blocks", !mini && !dock);
        var host = Get<StackPanel>("Blocks");
        var divider = Get<Border>("ExtraDivider");
        var children = new List<FrameworkElement>();
        foreach (int id in a.Order)
        {
            bool visible = (id & hidden) == 0;
            if (id == Preferences.Colors || id == Preferences.Language) visible &= ExtendedControls;
            if (id == Preferences.ProfileBar) visible &= preferences.Profiles.Count > 0;
            if (id == Preferences.Clock) visible &= temporary != null || preferences.Plan.Enabled || beforeIdle >= 0;
            if (compact)
                visible = id == Preferences.Brightness || visible && (id == Preferences.ProfileBar ||
                    id == Preferences.Presets && (preferences.Profiles.Count == 0 || (hidden & Preferences.ProfileBar) != 0));
            blocks[id].Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if ((id == Preferences.Language || id == Preferences.Frequency) && !children.Contains(divider))
                children.Add(divider);
            children.Add(blocks[id]);
        }
        if (!children.SequenceEqual(host.Children.Cast<FrameworkElement>()))
        {
            host.Children.Clear();
            foreach (var item in children) host.Children.Add(item);
        }
        divider.Visibility = !compact && ((hidden & 8) == 0 || ExtendedControls && (hidden & 16) == 0) ? Visibility.Visible : Visibility.Collapsed;
        ShowSection("CompactButtons", compact && ((hidden & 8) == 0 || ExtendedControls && (hidden & 4) == 0));
        ShowSection("ToneShort", ExtendedControls && (hidden & Preferences.Colors) == 0);
        ShowSection("HzShort", (hidden & Preferences.Frequency) == 0);
        Get<UniformGrid>("ProfileButtons").Columns = compact ? 3 : 2;
        Get<UniformGrid>("Presets").Margin = new Thickness(-3,4,-3,0);
        Get<TextBlock>("LightValue").FontSize = compact ? 25 : 34;
        light.Margin = new Thickness(0,3,0,compact ? 3 : 10);
        UpdateCompact();
    }

    void MoveSection(int item, int index)
    {
        var order = lookDraft.Order.ToList();
        if (index < 0 || index >= order.Count || order[index] == item) return;
        order.Remove(item);
        order.Insert(index, item);
        lookDraft.Order = order.ToArray();
        RenderOrder();
        PreviewLook();
    }

    void RenderOrder()
    {
        var list = Get<StackPanel>("Sections");
        foreach (var old in list.Children.OfType<DockPanel>()) old.Children.Clear();
        list.Children.Clear();
        foreach (var id in lookDraft.Order)
        {
            int index = list.Children.Count;
            var row = new DockPanel { AllowDrop = true, Background = Brushes.Transparent, Margin = new Thickness(0,2,0,2) };
            var grip = new TextBlock { Text = "⠿", FontSize = 20, Foreground = Paint("#BBC6DA"), Cursor = Cursors.SizeAll,
                Width = 28, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Перетащите раздел" };
            grip.MouseMove += (s,e) =>
            {
                if (e.LeftButton == MouseButtonState.Pressed)
                    DragDrop.DoDragDrop(grip, new DataObject("Luma.Order", id.ToString()), DragDropEffects.Move);
            };
            row.Drop += (s,e) =>
            {
                int source;
                if (int.TryParse(e.Data.GetData("Luma.Order", false) as string, out source) && sections.ContainsKey(source))
                    MoveSection(source, index);
            };
            row.Children.Add(grip);
            foreach (int step in new[] { 1, -1 })
            {
                var move = Tile(step > 0 ? "↓" : "↑", false, () => MoveSection(id, index + step));
                move.ToolTip = step > 0 ? "Ниже" : "Выше";
                move.Width = 27;
                move.IsEnabled = index + step >= 0 && index + step < sections.Count;
                DockPanel.SetDock(move, Dock.Right);
                row.Children.Add(move);
            }
            row.Children.Add(sections[id]);
            list.Children.Add(row);
        }
    }

    void ApplyLook()
    {
        var a = preferences.Look;
        ApplyTheme(a);
        LayoutPanel(a, preferences.Hidden);
        win.Topmost = a.Pinned;
        Get<Button>("Pin").Foreground = Paint(a.Pinned ? "#FFCB6D" : "#E1E5EF");
        anchored = moved = false;
        Position();
        ApplyGlass();
        UpdateIcon();
    }

    void SaveQuick()
    {
        try { preferences.Save(configPath, monitors); }
        catch (Exception) { Status("Настройки не сохранены", "Проверьте доступ к папке Luma."); }
    }

    void TogglePin()
    {
        if (editing || trial != 0) return;
        preferences.Look.Pinned = win.Topmost = !win.Topmost;
        Get<Button>("Pin").Foreground = Paint(win.Topmost ? "#FFCB6D" : "#E1E5EF");
        SaveQuick();
    }

    void SetMode(int mode)
    {
        if (editing || installing || trial != 0) return;
        ClosePicker();
        preferences.Look.Mode = mode;
        LayoutPanel(preferences.Look, preferences.Hidden);
        SaveQuick();
        if (!win.IsVisible) Reopen();
    }

    Rect WorkArea(Forms.Screen screen)
    {
        if (screen == null) return SystemParameters.WorkArea;
        var source = PresentationSource.FromVisual(win);
        if (source == null || source.CompositionTarget == null) return SystemParameters.WorkArea;
        var transform = source.CompositionTarget.TransformFromDevice;
        var area = screen.WorkingArea;
        return new Rect(transform.Transform(new Point(area.Left, area.Top)),
            transform.Transform(new Point(area.Right, area.Bottom)));
    }

    Rect SelectedArea()
    {
        var device = selectedMonitor == null ? "" : selectedMonitor.Device;
        return WorkArea(Forms.Screen.AllScreens.FirstOrDefault(x => x.DeviceName == device));
    }

    Rect AreaAt(double x, double y)
    {
        var source = PresentationSource.FromVisual(win);
        if (source == null || source.CompositionTarget == null) return SystemParameters.WorkArea;
        var point = source.CompositionTarget.TransformToDevice.Transform(new Point(x,y));
        return WorkArea(Forms.Screen.FromPoint(new System.Drawing.Point((int)point.X,(int)point.Y)));
    }

    void DragPanel(object sender, MouseButtonEventArgs e)
    {
        if (editing || e.LeftButton != MouseButtonState.Pressed) return;
        win.DragMove();
        moved = true;
        var a = preferences.Look;
        var area = WorkArea(Forms.Screen.FromHandle(new WindowInteropHelper(win).Handle));
        if (a.Snap)
        {
            if (Math.Abs(win.Left - area.Left) < 22) win.Left = area.Left;
            if (Math.Abs(win.Top - area.Top) < 22) win.Top = area.Top;
            if (Math.Abs(win.Left + win.Width - area.Right) < 22) win.Left = area.Right - win.Width;
            if (Math.Abs(win.Top + win.ActualHeight - area.Bottom) < 22) win.Top = area.Bottom - win.ActualHeight;
        }
        Position();
        if (a.Anchor == 6)
        {
            a.Left = (int)Math.Round(win.Left);
            a.Top = (int)Math.Round(win.Top);
            SaveQuick();
        }
    }

    static double Clamp(double x, double lower, double upper)
    {
        return Math.Max(lower, Math.Min(x, upper));
    }

    void Position()
    {
        if (editing || win.ActualHeight <= 0) return;
        var a = preferences.Look;
        var area = SelectedArea();
        double x = area.Right - win.Width - 16, y = area.Bottom - win.ActualHeight - 16;
        if (a.Anchor == 1 || a.Anchor == 3) x = area.Left + 16;
        if (a.Anchor == 2 || a.Anchor == 3) y = area.Top + 16;
        if (a.Anchor == 6 && a.Left != int.MinValue) { x = a.Left; y = a.Top; }
        if (a.Anchor == 4 || a.Anchor == 5)
        {
            if (!anchored)
            {
                var p = Forms.Cursor.Position;
                System.Drawing.Point center;
                if (a.Anchor == 5 && wheel != null && wheel.TryCenter(out center)) p = center;
                var source = PresentationSource.FromVisual(win);
                if (source != null)
                {
                    Point pt = source.CompositionTarget.TransformFromDevice.Transform(new Point(p.X,p.Y));
                    anchorX = pt.X; anchorY = pt.Y; anchored = true;
                }
            }
            if (anchored) { area = AreaAt(anchorX,anchorY); x = anchorX - win.Width/2; y = anchorY - win.ActualHeight - 12; }
        }
        if (moved) { x = win.Left; y = win.Top; }
        if (moved || a.Anchor == 6 && a.Left != int.MinValue)
            area = AreaAt(x + win.Width/2, y + win.ActualHeight/2);
        Get<ScrollViewer>("MainScroll").MaxHeight = Math.Max(200, area.Height - 90);
        win.Left = Clamp(x, area.Left, area.Right - win.Width);
        win.Top = Clamp(y, area.Top, area.Bottom - win.ActualHeight);
    }
}
