using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

partial class Luma
{
    static void Expect(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException("Schedule: " + detail);
    }

    public static void CheckSchedule(string folder)
    {
        DateTime day = new DateTime(2026, 12, 21);
        var plan = new Schedule(true, 10, new[] {
            new Schedule.Point(1435, 20), new Schedule.Point(420, 80) });
        Expect(plan.Points[0].Time == "07:00" && Schedule.Parse("7:05") == 425, "time format");
        Expect(plan.LevelAt(day) == 50 && plan.LevelAt(day.AddMinutes(5)) == 20, "midnight fade");
        Expect(plan.Start(day) == day.AddMinutes(-5) && plan.Next(day) == day.AddHours(7), "daily cycle");
        Expect(plan.LevelAt(day.AddMinutes(425)) == 50, "rising transition");
        var close = new Schedule(true, 60, new[] {
            new Schedule.Point(60, 100), new Schedule.Point(62, 0) });
        Expect(close.LevelAt(day.AddMinutes(61)) == 50 && close.LevelAt(day.AddMinutes(62)) == 100,
            "short gap between points");
        var instant = new Schedule(true, 0, plan.Points);
        Expect(instant.LevelAt(day.AddHours(7)) == 80, "instant change");
        var fadeIn = new BrightnessFade(plan, day.AddHours(8), 20);
        Expect(fadeIn.Value(day.AddHours(8).AddSeconds(15)) == 50, "resume from actual level");

        string path = Path.Combine(folder, "settings.xml");
        var prefs = new Preferences { Plan = plan, Step = 8 };
        prefs.Save(path);
        Expect(Preferences.Load(path).Plan.SameAs(plan), "round trip");
        var xml = System.Xml.Linq.XElement.Load(path);
        xml.Element("schedule").Remove();
        xml.Save(path);
        var legacy = Preferences.Load(path);
        Expect(!legacy.Plan.Enabled && legacy.Step == 8, "upgrade from 1.2");
        xml.Add(new System.Xml.Linq.XElement("schedule", "invalid"));
        xml.Save(path);
        Expect(!Preferences.Load(path).Plan.Enabled && Preferences.Load(path).Step == 8,
            "invalid plan must not erase other preferences");
        File.Delete(path);

        var w = new Luma(folder);
        w.Setup();
        w.Enable(true);
        w.ToggleSettings();
        w.SelectTab(true);
        w.Get<CheckBox>("UseSchedule").IsChecked = true;
        w.AddPoint();
        Expect(w.scheduleRows.Count == 6, "add");
        w.scheduleRows[5].Remove.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Expect(w.scheduleRows.Count == 5, "delete");
        w.scheduleRows[0].Time.Text = "07:00";
        w.SaveSettings();
        Expect(w.editing && !File.Exists(path), "reject duplicate time");
        w.scheduleRows[0].Time.Text = "24:10";
        w.SaveSettings();
        Expect(w.editing && !File.Exists(path), "reject invalid time");
        w.levelEditors[0].Value = 33;
        var reset = w.Get<Button>("Defaults");
        reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Expect(w.ReadScheduleEditor().SameAs(new Schedule()) && w.levelEditors[0].Value == 33, "reset schedule only");
        w.Get<Slider>("FadeMinutes").Value = 0;
        var curve = w.Get<Canvas>("Curve");
        var line = (System.Windows.Shapes.Polyline)curve.Children[6];
        int last = line.Points.Count - 1;
        Expect(line.Points[last].X - line.Points[last - 1].X < .001, "instant change at midnight");
        w.SelectTab(false);
        reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Expect(w.ReadScheduleEditor().FadeMinutes == 0 && w.levelEditors[0].Value == 20, "reset general only");
        w.CloseSettings();

        int value = 20, writes = 0, reads = 0;
        Func<Task<int>> read = () => { reads++; return Task.FromResult(value); };
        Func<int, Task<int>> write = n => { writes++; value = n; return Task.FromResult(n); };
        Action<DateTime> tick = time => w.ScheduleTick(time, read, write).GetAwaiter().GetResult();
        var start = day.AddHours(7);
        tick(start);
        Expect(reads == 0 && writes == 0, "disabled by default");
        w.preferences.Plan = plan;
        tick(start);
        for (int second = 1; second <= 600; second++)
        {
            int before = value;
            tick(start.AddSeconds(second));
            Expect(value >= before && value - before <= 1, "smooth increase");
        }
        Expect(value == 80 && writes == 60 && reads == 1, "skip identical writes");
        w.pausedUntil = plan.Next(start);
        value = 40;
        tick(day.AddHours(18));
        Expect(value == 40 && writes == 60, "manual hold");
        for (int second = 0; second <= 600; second += 10)
            tick(day.AddMinutes(1435).AddSeconds(second));
        Expect(value == 20 && writes == 80, "resume at next point across midnight");
        value = 50;
        tick(day.AddDays(1).AddHours(9));
        tick(day.AddDays(1).AddHours(9).AddSeconds(30));
        Expect(value == 80, "wake after missed point");
        w.preferences.Plan = instant;
        w.RestartSchedule();
        w.scheduleTimer.Stop();
        value = -1;
        tick(start);
        value = 30;
        tick(start.AddSeconds(30));
        Expect(value == 30, "back off after a failed read");
        tick(start.AddMinutes(1));
        Expect(value == 80, "retry after reconnection");
        w.HotkeyPressed(-1);
        w.timer.Stop();
        Expect(w.pausedUntil > DateTime.Now && w.brightnessDelta < 0, "hotkey pauses schedule");
        w.brightnessDelta = 0;
        w.RestartSchedule();
        w.scheduleTimer.Stop();
        w.light.Value = 42;
        w.timer.Stop();
        Expect(w.pausedUntil > DateTime.Now && w.pending[Panel.Brightness] == 42, "manual brightness");
        w.pending.Clear();
        w.win.Close();
    }
}
