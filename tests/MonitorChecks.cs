using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;

partial class Luma
{
    internal static void CheckMonitors(string root)
    {
        var a = new MonitorTarget(MonitorTarget.Key("MSI#1"), "DISPLAY1", MonitorTarget.MSI, "", false);
        var b = new MonitorTarget(MonitorTarget.Key("MSI#2"), "DISPLAY2", MonitorTarget.MSI, "", false);
        var other = new MonitorTarget(MonitorTarget.Key("Dell#3"), "DISPLAY3", "DEL1234", "Office", true);
        var clone = new MonitorTarget(other.Id, "DISPLAY3", "DEL1234", "Office", true, true);
        Expect(!clone.On(new[] {clone}, clone.Device) && MonitorTarget.Default(new[] { clone }) == null, "reject ambiguous targets");
        Expect(!a.On(new[] {b,other}, a.Device) && !a.On(new[] {a,b}, b.Device), "disconnect and renumber");
        Expect(a.On(new[] {b,a}, a.Device) && MonitorTarget.Default(new[] {other,a}) == a, "stable selection");
        Expect(Panel.Percent(120,240) == 50 && Panel.Raw(75,200) == 150 && Panel.Percent(0,0) < 0 &&
            Panel.Percent(300,240) < 0 && Panel.Raw(101,100) < 0 && Panel.Percent(Panel.Raw(51,20),20) == 50, "native scales");
        Expect(Panel.Supports(false, Panel.Brightness) && !Panel.Supports(false, Panel.ColorPreset) &&
            !Panel.Supports(false, Panel.OsdLanguage) && !Panel.Supports(true, 0x60), "vendor commands isolated");
        var w = new Luma(root);
        w.Setup();
        var original = new Preferences { Step = 17 };
        original.Profiles.Add(new Profile { Name = "Игра", Brightness = 75, Color = 5, Hz = 240 });
        original.Save(w.configPath);
        w.LoadMonitorSettings(new[] {other, a, b});
        Expect(w.selectedMonitor == a && w.preferences.Step == 17, "migrate MSI");
        w.monitors.Rename("Игровой");
        w.RememberMode("1920×1080",240);
        string first = w.ModeFile;
        w.ChangeTarget(b);
        Expect(w.ScreenName != "Игровой" && !w.Approved("1920×1080",240) &&
            w.preferences.Profiles.Count == 0 && !w.preferences.Plan.Enabled, "isolated twin");
        w.preferences.Levels[0] = 37;
        w.ChangeTarget(other);
        Expect(!w.ExtendedControls && w.Get<FrameworkElement>("ColorBlock").Visibility == Visibility.Collapsed &&
            w.Get<FrameworkElement>("LanguageBlock").Visibility == Visibility.Collapsed, "generic controls");
        w.ToggleSettings();
        w.Get<TextBox>("ScreenAlias").Text = "Работа";
        w.SaveSettings();
        Expect(!w.editing && w.ScreenName == "Работа", "alias save");
        w.ChangeTarget(a);
        Expect(w.ScreenName == "Игровой" && w.Approved("1920×1080",240) && w.preferences.Profiles.Single().Hz == 240,
            "restore settings");
        w.LoadMonitorSettings(new[] {b,other});
        Expect(w.selectedMonitor.Id == a.Id && w.selectedMonitor.Device == "", "no fallback on unplug");
        w.ChangeTarget(b);
        Expect(w.preferences.Levels[0] == 37, "separate presets");
        Expect(Preferences.Import(w.configPath, a.Id).Step == 17, "screen-aware backup");
        string export = Path.Combine(root,"portable.xml");
        w.preferences.Save(export);
        Expect(!File.ReadAllText(export).Contains("displays") && Preferences.Import(export).Levels[0] == 37, "private export");
        original.Save(w.configPath);
        w.LoadMonitorSettings(new[] {other});
        Expect(!w.ExtendedControls && w.preferences.Profiles.Count == 0, "reserve MSI settings");
        w.ChangeTarget(a);
        Expect(w.preferences.Step == 17 && w.preferences.Profiles.Single().Color == 5, "late MSI return");
        original.Save(w.configPath);
        w.LoadMonitorSettings(new MonitorTarget[0]);
        w.ChangeTarget(a);
        Expect(w.preferences.Step == 17 && w.preferences.Profiles.Count == 1, "cold start before monitor wake");
        w.RenderScreens(new[] {a,b,other,clone});
        var list = w.Get<StackPanel>("ScreenRows");
        Expect(list.Children.Count == 4 && !list.Children[3].IsEnabled, "disable mirrored choice");
        w.ClosePicker();
        w.scheduleTimer.Stop();
        w.win.Close();
        foreach (var path in new[] { first, w.configPath, export, w.BackupFile("previous") }) File.Delete(path);
    }
}
