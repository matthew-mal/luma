using System;
using System.IO;
using System.Linq;
using System.Windows.Controls;
using System.Xml.Linq;

partial class Luma
{
    public static void CheckSmart(string root)
    {
        var date = new DateTime(2026, 3, 20);
        var place = new Sun(0, 0);
        int rise = place.Minute(date, 1).Value;
        int sunset = place.Minute(date, 2).Value;
        Expect(Math.Abs((sunset - rise + 1440) % 1440 - 720) < 15, "equinox");
        var plan = new Schedule(true, 10, new[] {
            new Schedule.Point(480, 70, 5, 1, -30), new Schedule.Point(1260, 30, 4, 2, 45),
            new Schedule.Point(720, 90) }) { Location = place };
        Expect(plan.Resolved(date).Any(p => p.Minute == 720), "fixed point");
        Expect(Schedule.ParseXml(plan.ToXml()).SameAs(plan), "solar XML");
        var pole = new Sun(80, 10);
        plan.Location = pole;
        Expect(plan.Resolved(new DateTime(2026,6,21))[0].Minute == 480, "polar fallback");
        Expect(plan.Resolved(new DateTime(2026,12,21))[0].Minute == 480, "polar night");
        // Choose longitude relative to local time to make sunset cross midnight on every test host.
        double longitude = TimeZoneInfo.Local.GetUtcOffset(date).TotalHours * 15 - 72;
        longitude = (longitude + 540) % 360 - 180;
        var late = new Sun(0, longitude);
        var rollover = new Schedule(true, 7, new[] {
            new Schedule.Point(720, 80), new Schedule.Point(1380, 20, 4, 2, 120)
        }) { Location = late };
        int spill = late.Minute(date, 2).Value + 120 - 1440;
        var nextDay = date.AddDays(1);
        Expect(spill >= 0 && rollover.Next(date.AddHours(18)) == nextDay.AddMinutes(spill)
            && rollover.Current(nextDay.AddMinutes(spill)).Color == 4, "sunset after midnight");

        var o = new Comfort { Idle = true, KeepBright = "movie.exe" };
        var apps = new AppObservation { Fullscreen = true, Foreground = "test" };
        var all = new AppRule { Trigger = AppRule.AnyFull, App = "fullscreen" };
        var rules = new System.Collections.Generic.List<AppRule> { all };
        Expect(apps.Match(rules, null) == all && apps.Match(rules, null, "TEST.exe") == null, "full exclusions");
        all.Disabled = true;
        Expect(apps.Match(rules, null) == null, "disabled");
        Expect(!ShouldDim(o, 300, true, apps) && ShouldDim(o, 300, false, apps) && !ShouldDim(o, 299, false, apps), "idle");
        apps.Running.Add("MOVIE");
        Expect(!ShouldDim(o, 300, false, apps), "video");
        var timer = new Hold { Until = date };
        Expect(timer.Ended(date, null) && !timer.Ended(date.AddSeconds(-1), null), "timer");
        timer.App = "movie";
        Expect(!timer.Ended(date, apps) && timer.Ended(date, new AppObservation()), "until close");
        string path = Path.Combine(root, "rollback.xml");
        File.WriteAllText(path, "current");
        try { PreviousBuild.Restore(path, new byte[] {1}, () => { throw new IOException(); }); } catch (IOException) { }
        Expect(File.ReadAllText(path) == "current", "failed rollback");
        string exe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Luma.exe");
        var archive = new PreviousBuild(path);
        archive.Capture(exe, path);
        byte[] binary, xml;
        Expect(archive.Read(out binary, out xml) == PreviousBuild.Inspect(exe) &&
            binary.SequenceEqual(File.ReadAllBytes(exe)) && xml.SequenceEqual(File.ReadAllBytes(path)), "rollback copy");
        File.AppendAllText(path + ".previous.xml", "tamper");
        bool refused = false;
        try { archive.Read(out binary, out xml); } catch (InvalidDataException) { refused = true; }
        Expect(refused, "reject corrupt rollback");
        PreviousBuild.Restore(path, new byte[] { 42 }, () => { });
        Expect(File.ReadAllBytes(path).Single() == 42, "restore old settings");
        foreach (var suffix in new[] { "", ".before-rollback", ".previous", ".previous.sha256", ".previous.xml" })
            File.Delete(path + suffix);

        var w = new Luma(root);
        w.Setup();
        w.preferences.Plan = plan;
        w.preferences.Extra = new Comfort { ExitDelay = 12, Quiet = true, Idle = true, Style = 2,
            X = 122, Y = 330, Scale = 150, Duration = 22, Hours = 0, Exceptions = "player.exe" };
        w.preferences.Profiles.Add(new Profile { Name = "Game", Brightness = 80 });
        all.Target = w.preferences.Profiles[0];
        w.preferences.Rules.Add(all);
        w.ToggleSettings();
        foreach (var page in pages) w.OpenTab(page);
        w.SaveSettings();
        w.scheduleTimer.Stop();
        Expect(!w.editing && w.pending.Count == 0, "smart settings save");
        var saved = Preferences.Import(w.configPath);
        Expect(saved.Plan.SameAs(plan) && saved.Rules.Single().Disabled && saved.Rules[0].Trigger == AppRule.AnyFull &&
            saved.Extra.Quiet && saved.Extra.ExitDelay == 12 && saved.Extra.Style == 2 && saved.Extra.X == 122 &&
            saved.Extra.Hours == 0 && saved.Extra.Idle && saved.Extra.Exceptions == "player.exe", "smart roundtrip");
        var old = XElement.Load(w.configPath);
        old.Element("comfort").Remove();
        old.Element("automation").Elements("rule").Remove();
        old.Element("schedule").ReplaceWith(new Schedule().ToXml());
        old.Element("automation").SetAttributeValue("delay", 8);
        old.Save(w.configPath);
        Expect(Preferences.Import(w.configPath).Extra.ExitDelay == 8, "legacy exit delay");
        File.Delete(w.configPath);
        w.win.Close();
    }
}
