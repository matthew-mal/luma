using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;

partial class Luma
{
    public static void CheckAutomation(string root)
    {
        DateTime monday = new DateTime(2026, 12, 21);
        var weekday = new Schedule(true, 0, new[] {
            new Schedule.Point(480, 70, 5), new Schedule.Point(1260, 30) });
        var weekend = new Schedule(true, 10, new[] {
            new Schedule.Point(600, 80), new Schedule.Point(1435, 20, 4) });
        var plan = new Schedule(true, new[] { weekday, weekday, weekday, weekday, weekday, weekend, weekend });
        Expect(plan.Start(monday) == monday.AddMinutes(-5) && plan.Next(monday) == monday.AddHours(8),
            "week rollover");
        Expect(plan.LevelAt(monday) == 50 && plan.Current(monday).Color == 4 &&
            plan.LevelAt(monday.AddHours(8)) == 70, "Sunday fade into Monday");
        Expect(plan.Next(monday.AddDays(4).AddHours(22)) == monday.AddDays(5).AddHours(10), "weekend start");
        Expect(Schedule.FromXml(plan.ToXml()).SameAs(plan), "weekly XML");

        var w = new Luma(root);
        w.Setup();
        w.Enable(true);
        var prev = w.BackupFile("previous");
        Expect(File.Exists(prev) && Preferences.Import(prev).Step == 7, "backup of previous settings");
        w.preferences.Plan = plan;
        int colorWrites = 0, level = 50;
        w.setScheduledColor = c => { colorWrites++; return Task.FromResult(c); };
        Action<DateTime> tick = t => w.ScheduleTick(t, () => Task.FromResult(level),
            n => { level = n; return Task.FromResult(n); }).GetAwaiter().GetResult();
        tick(monday);
        tick(monday.AddSeconds(1));
        Expect(colorWrites == 1 && w.color == 4, "set color once per transition");
        tick(monday.AddHours(8));
        tick(monday.AddHours(21));
        Expect(colorWrites == 2 && w.color == 5 && level == 30, "skip color");
        w.PauseSchedule(-2);
        Expect(w.pausedUntil == DateTime.Today.AddDays(1), "pause until tomorrow");
        w.pausedUntil = DateTime.MinValue;

        var game = new Profile { Name = "Game", Brightness = 80, Hz = 240 };
        var film = new Profile { Name = "Film", Color = 4 };
        var prefs = new Preferences { Automatic = true, Plan = plan, NightProfile = film,
            NotifyProfiles = false, NotifyReturn = false, Delay = 4 };
        prefs.Profiles.Add(game);
        prefs.Profiles.Add(film);
        var running = new AppRule { App = "player", Trigger = AppRule.Running, Target = film };
        var focus = new AppRule { App = "game", Trigger = AppRule.Active, Target = film };
        var full = new AppRule { App = "game", Trigger = AppRule.Fullscreen, Target = game };
        prefs.Rules.AddRange(new[] { running, focus, full });
        prefs.Save(w.configPath);
        var imported = Preferences.Import(w.configPath);
        Expect(imported.Rules.Count == 3 && imported.NightProfile == imported.Profiles[1] &&
            imported.Rules[2].Target == imported.Profiles[0] && imported.Plan.SameAs(plan), "portable rules");
        w.Backup("update");
        var bad = XElement.Load(w.configPath);
        bad.Element("automation").Element("rule").SetAttributeValue("profile", "missing");
        bad.Save(w.configPath);
        bool failed = false;
        try { Preferences.Import(w.configPath); } catch (InvalidDataException) { failed = true; }
        Expect(failed && Preferences.Import(w.BackupFile("update")).Automatic, "reject broken links");
        bad.Element("automation").Remove();
        bad.Save(w.configPath);
        File.Delete(w.BackupFile("update"));
        w.BackupLegacy();
        Expect(Preferences.Import(w.BackupFile("update")).Rules.Count == 0, "legacy backup");
        w.RememberMode("1920×1080", 165);
        Expect(w.Approved("1920×1080", 165) && !w.Approved("1920×1080", 240) &&
            !w.Approved("2560×1440", 165), "local rate approvals");

        var state = new AppObservation { Foreground = "GAME" };
        state.Running.Add("player");
        Expect(state.Match(prefs.Rules, null) == focus, "active beats running");
        state.Fullscreen = true;
        Expect(state.Match(prefs.Rules, null) == full, "fullscreen priority");
        state.Foreground = "browser";
        Expect(state.Match(prefs.Rules, null) == running, "running fallback");
        state.Running.Clear();
        Expect(state.Match(prefs.Rules, null) == null, "exit");
        var delay = new RuleDelay();
        Expect(!delay.Stable(full, monday, 3) && !delay.Stable(null, monday.AddSeconds(1), 3) &&
            !delay.Stable(full, monday.AddSeconds(2), 3) && delay.Stable(full, monday.AddSeconds(5), 3), "Alt+Tab");

        w.preferences = prefs;
        var original = new Profile { Brightness = 55, Color = 5, Hz = 165 };
        Func<Profile, Task<Transition>> simulate = item =>
        {
            var desired = Combine(original, w.activeOverride, item);
            return Task.FromResult(new Transition { Baseline = original, Applied = item, Actual = new Profile {
                Brightness = desired.Brightness >= 0 ? desired.Brightness : original.Brightness,
                Color = desired.Color == 0 ? original.Color : desired.Color } });
        };
        Expect(w.SwitchMode(game, full, false, simulate).Result && w.light.Value == 80 &&
            w.Reason().Contains("game.exe") && w.Get<Button>("ScheduleAction").Content.ToString() == "Вернуть", "apply and explain profile");
        tick(monday.AddHours(8));
        Expect(w.light.Value == 80, "hold schedule during override");
        Expect(Combine(original, game, film).Hz == 165 && w.SwitchMode(film, null, true, simulate).Result &&
            w.nightOn && w.color == 4 && w.light.Value == 55, "night and rate restore");
        Expect(w.SwitchMode(null, null, false, simulate).Result && w.temporary == null &&
            !w.nightOn && w.color == 5 && w.light.Value == 55, "restore baseline");
        w.starting = new Hold { Until = monday.AddMinutes(15) };
        Expect(w.SwitchMode(game, null, false, simulate).Result && w.hold != null && w.light.Value == 80, "start hold");
        w.starting = null;
        Expect(w.SwitchMode(null, null, false, simulate).Result && w.hold == null && w.light.Value == 55, "end hold");
        tick(monday.AddHours(8));
        Expect(w.light.Value == 70, "resume schedule");
        w.ToggleSettings();
        w.OpenTab("Rule");
        w.drafts[0].Name = "Play";
        w.SelectTab(true);
        w.SelectDay(0);
        w.scheduleRows[0].Level.Value = 65;
        w.CopyDays(0, 5);
        w.SaveSettings();
        w.scheduleTimer.Stop();
        var changed = Preferences.Import(w.configPath);
        Expect(changed.Rules[2].Target.Name == "Play" && changed.Plan.Days[4].Points[0].Level == 65 &&
            changed.Plan.Days[5].Points[0].Level == 80, "rename and copy weekdays");
        w.ToggleSettings();
        w.ImportFile(w.BackupFile("update"));
        w.CloseSettings();
        Expect(w.preferences.Rules.Count == 3, "cancel import");
        w.win.Close();
        foreach (string file in new[] { w.configPath, prev, w.BackupFile("update"), w.ModeFile }) File.Delete(file);
    }
}
