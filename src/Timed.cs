using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

partial class Luma
{
    sealed class Hold
    {
        public DateTime Until;
        public string App;
        public bool Ended(DateTime now, AppObservation state)
        {
            return App == null ? now >= Until : state != null && !state.Running.Contains(App);
        }

        public string Label(DateTime now)
        {
            if (Until==DateTime.MaxValue) return "Сцена · до отмены";
            return App != null ? "До выхода из " + App + ".exe" :
                "Осталось " + Math.Max(0, Math.Ceiling((Until-now).TotalMinutes)) + " мин · до " + Until.ToString("HH:mm");
        }
    }

    Hold hold, starting;
    bool pollingHold;

    void TimedMenu(FrameworkElement anchor, Profile selected)
    {
        var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom };
        if (hold != null)
        {
            var stop = new MenuItem { Header = "Завершить временный профиль" };
            stop.Click += delegate { DismissRule(); };
            menu.Items.Add(stop);
        }
        foreach (var p in preferences.Profiles.Where(p => selected == null || p == selected))
        {
            var group = new MenuItem { Header = new TextBlock { Text = p.Name } };
            var items = selected == null ? group.Items : menu.Items;
            if (selected == null) menu.Items.Add(group);
            foreach (int duration in new[] {15, 30, 60, 120})
            {
                var item = new MenuItem { Header = "На " + duration + " мин" };
                item.Click += delegate { StartHold(p, new Hold { Until = DateTime.Now.AddMinutes(duration) }); };
                items.Add(item);
            }
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock { Text = "До  ", VerticalAlignment = VerticalAlignment.Center });
            var box = new TextBox { Text = DateTime.Now.AddHours(1).ToString("HH:mm"), Width = 58, MaxLength = 5 };
            row.Children.Add(box);
            var go = new Button { Content = "Применить", Margin = new Thickness(6,0,0,0), Padding = new Thickness(6,2,6,2) };
            row.Children.Add(go);
            Action launch = delegate
            {
                try
                {
                    var end = DateTime.Today.AddMinutes(Schedule.Parse(box.Text));
                    if (end <= DateTime.Now) end = end.AddDays(1);
                    menu.IsOpen = false;
                    StartHold(p, new Hold { Until = end });
                }
                catch (ArgumentException) { box.Background = System.Windows.Media.Brushes.MistyRose; box.Focus(); box.SelectAll(); }
            };
            go.Click += delegate { launch(); };
            box.PreviewKeyDown += (s,e) => { if (e.Key == Key.Enter) { e.Handled = true; launch(); } };
            items.Add(new MenuItem { Header = row, StaysOpenOnClick = true });
            var app = new MenuItem { Header = "До закрытия приложения…" };
            app.Click += delegate { Processes(anchor, name => StartHold(p, new Hold { App = name })); };
            items.Add(app);
        }
        menu.IsOpen = true;
    }

    async void StartHold(Profile profile, Hold timer)
    {
        if (ModeBusy() || !preferences.Profiles.Contains(profile)) return;
        starting = timer;
        try { await SwitchMode(profile, null, false); }
        finally { starting = null; }
    }

    async void PollHold(DateTime now)
    {
        if (pollingHold || hold == null || busy || closing || installing || trial != 0 ||
            pending.Count > 0 || brightnessDelta != 0 || now < retryRule) return;
        pollingHold = true;
        var current = hold;
        try
        {
            AppObservation state = null;
            if (current.App != null) state = await Task.Run(() => AppObservation.Read());
            if (current == hold && current.Ended(now, state) && !busy && !closing && !installing &&
                trial == 0 && pending.Count == 0 && brightnessDelta == 0)
            {
                if (beforeIdle >= 0)
                {
                    busy = true;
                    try { await RestoreIdle(); }
                    finally { busy = false; }
                }
                if (!closing && !installing) await SwitchMode(null, null, false);
            }
        }
        catch (Exception) { retryRule = now.AddSeconds(5); }
        finally { pollingHold = false; }
    }
}
