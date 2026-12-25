using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Forms = System.Windows.Forms;

partial class Luma
{
    Window ringWindow;
    TextBlock ringLevel;

    internal static int Sector(double x, double y)
    {
        if (x*x+y*y < 54*54) return -1;
        return ((int)Math.Floor(Math.Atan2(x,-y)*3/Math.PI + 6.5)) % 6;
    }

    void CloseRing()
    {
        if (ringWindow == null) return;
        var old = ringWindow;
        ringWindow = null;
        ringLevel = null;
        old.Close();
    }

    void OpenRing(bool preview)
    {
        if (ringWindow != null) { CloseRing(); return; }
        if (closing || installing || trial != 0 || editing && !preview) return;
        var cursor = Forms.Cursor.Position;
        var area = WorkArea(Forms.Screen.FromPoint(cursor));
        var source = PresentationSource.FromVisual(preview ? settings : win);
        if (source == null) return;
        var center = source.CompositionTarget.TransformFromDevice.Transform(new Point(cursor.X,cursor.Y));
        const double half = 170;
        var face = new Canvas { Width = 340, Height = 340, Background = Brushes.Transparent };
        ringWindow = new Window { Content = face, Width = 340, Height = 340, Topmost = true, ShowInTaskbar = false,
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true,
            Background = Brushes.Transparent, Left = Clamp(center.X-half,area.Left,area.Right-340),
            Top = Clamp(center.Y-half,area.Top,area.Bottom-340) };
        var circle = new Ellipse { Width = 332, Height = 332, Fill = Paint("#191D26"), Stroke = Paint("#454C5D"), StrokeThickness = 2 };
        Canvas.SetLeft(circle,4); Canvas.SetTop(circle,4);
        face.Children.Add(circle);
        var actions = preview ? actionsDraft : preferences.Tools.Actions;
        var petals = new Border[6];
        var titles = new TextBlock[6];
        int hover = -1;
        for (int i=0; i<6; i++)
        {
            double angle = i*Math.PI/3;
            titles[i] = new TextBlock { Text = actions[i].TrimStart('@'), TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center,
                FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Paint("#E1E5EF") };
            var tile = petals[i] = new Border { Width = 94, Height = 47, Padding = new Thickness(5,0,5,0),
                Child = titles[i], CornerRadius = new CornerRadius(17), Background = Paint("#2B303B") };
            Canvas.SetLeft(tile,half-47+Math.Sin(angle)*118);
            Canvas.SetTop(tile,half-23.5-Math.Cos(angle)*119);
            face.Children.Add(tile);
        }
        var hub = new StackPanel { Width = 110 };
        hub.Children.Add(new TextBlock { Text = "☀", Foreground = Paint("#FFCB6D"), FontSize = 25, TextAlignment = TextAlignment.Center });
        ringLevel = new TextBlock { Text = Get<TextBlock>("LightValue").Text, Foreground = Paint("#F6F7FC"),
            TextAlignment = TextAlignment.Center, FontSize = 26, FontWeight = FontWeights.SemiBold };
        hub.Children.Add(ringLevel);
        hub.Children.Add(new TextBlock { Text = preview ? "Пример" : "Колёсико", TextAlignment = TextAlignment.Center,
            Foreground = Paint("#BBC6DA"), FontSize = 12 });
        Canvas.SetTop(hub,125); Canvas.SetLeft(hub,115); face.Children.Add(hub);
        Action<Point> move = pt =>
        {
            int next = Sector(pt.X-half,pt.Y-half);
            if (next == hover) return;
            hover = next;
            for (int j=0;j<6;j++)
            {
                petals[j].Background = Paint(j == next ? "#AFC4FF" : "#2B303B");
                titles[j].Foreground = Paint(j == next ? "#142449" : "#E1E5EF");
            }
        };
        Action choose = delegate
        {
            CloseRing();
            if (!preview && hover >= 0) RunAction(actions[hover]);
        };
        face.MouseMove += (s,e) => move(e.GetPosition(face));
        face.MouseLeftButtonUp += (s,e) => { move(e.GetPosition(face)); choose(); };
        face.MouseRightButtonUp += delegate { CloseRing(); };
        face.MouseWheel += (s,e) => { if (!preview) ChangeBy(Math.Sign(e.Delta)*preferences.WheelStep); };
        ringWindow.PreviewKeyDown += (s,e) => { if (e.Key == Key.Escape) CloseRing(); };
        ringWindow.PreviewKeyUp += (s,e) =>
        {
            var released = e.Key == Key.System ? e.SystemKey : e.Key;
            if (KeyInterop.VirtualKeyFromKey(released) == (preferences.Tools.Key & 65535) && hover >= 0) choose();
        };
        ringWindow.Deactivated += delegate { CloseRing(); };
        ringWindow.Show();
        if (ringWindow != null) { ringWindow.Activate(); FadeIn(face); }
    }

    void RunAction(string name)
    {
        if (name.StartsWith("@"))
        {
            int index = preferences.Profiles.FindIndex(p => p.Name == name.Substring(1));
            if (index >= 0) ApplyProfile(index);
            return;
        }
        switch (name)
        {
            case "Ярче": ChangeBy(preferences.Step); break;
            case "Темнее": ChangeBy(-preferences.Step); break;
            case "Ночной": ChangeTemporary(null,!nightOn); break;
            case "Затемнение": ToggleDark(); break;
            case "Перерыв": ShowBreak(false); break;
            case "Настройки": ToggleSettings(); break;
            case "Расписание": ToggleSettings(); if (editing) OpenTab("Schedule"); break;
            case "Профили": ToggleSettings(); if (editing) OpenTab("Profile"); break;
            case "Экраны": ShowPanel(); ShowMonitorMenu(); break;
            default: Reopen(); break;
        }
    }
}
