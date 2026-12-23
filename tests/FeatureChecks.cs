using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Xml.Linq;

partial class Luma
{
    void Click(string name)
    {
        Get<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    public static void CheckFeatures(string folder)
    {
        int rest = 0;
        Expect(TrayWheel.Steps(ref rest, 60) == 0 && TrayWheel.Steps(ref rest, 60) == 1 &&
            TrayWheel.Steps(ref rest, -240) == -2 && rest == 0, "fine wheel and direction");
        var version = new Version(1, 4, 0, 0);
        Expect(Releases.Notes(Releases.Installed).GetAwaiter().GetResult().StartsWith("Luma " + Releases.Installed.ToString(3)),
            "embedded changelog matches version");
        string json = "{\"tag_name\":\"v1.4.0\",\"body\":\"## News\\n- **Profiles**\"}";
        Expect(Releases.ParseNotes(version, json) == "News\n• Profiles", "release text");
        bool rejected = false;
        try { Releases.ParseNotes(version, json.Replace("1.4.0", "1.5.0")); }
        catch (InvalidDataException) { rejected = true; }
        Expect(rejected, "wrong release tag");

        var w = new Luma(folder);
        w.Setup();
        w.Apply(Panel.Brightness, 48);
        w.Apply(Panel.ColorPreset, 5);
        w.Enable(true);
        w.ToggleSettings();
        w.Click("ProfileTab");
        w.Click("AddProfile");
        Expect(w.draft.Brightness == 48 && w.draft.Color == 5 && w.draft.Hz == 0, "capture current");
        w.Get<TextBox>("ProfileName").Text = "Work";
        w.draft.Key = w.brighter;
        w.SaveSettings();
        Expect(w.editing && !File.Exists(w.configPath), "profile hotkey conflict");
        w.draft.Key = Hotkeys.Chord(3, 0x31);
        w.Click("AddProfile");
        w.Get<TextBox>("ProfileName").Text = "work";
        w.SaveSettings();
        Expect(w.editing && !File.Exists(w.configPath), "duplicate profile");
        w.Get<TextBox>("ProfileName").Text = "Warm";
        w.Get<CheckBox>("IncludeLight").IsChecked = false;
        w.draft.Color = 4;
        w.Click("PanelTab");
        w.Get<Slider>("WheelStep").Value = 9;
        w.Get<CheckBox>("Indicator").IsChecked = false;
        w.sections[Preferences.Language].IsChecked = false;
        w.SelectPosition(2);
        w.SaveSettings();
        var saved = Preferences.Load(w.configPath);
        Expect(!w.editing && saved.Profiles.Count == 2 && saved.Profiles[0].Key == Hotkeys.Chord(3, 0x31)
            && saved.Profiles[1].Brightness == -1 && saved.Profiles[1].Color == 4, "profile persistence");
        Expect(saved.Position == 2 && !saved.Indicator && saved.WheelStep == 9 &&
            w.Get<Grid>("LanguageBlock").Visibility == Visibility.Collapsed, "panel persistence");
        w.ShowIndicator(50, saved.Position);
        Expect(w.indicator == null, "indicator disabled");
        w.ToggleSettings();
        w.Click("ProfileTab");
        w.Click("RemoveProfile");
        w.CloseSettings();
        Expect(w.preferences.Profiles.Count == 2, "cancel edits");
        w.preferences.Plan = new Schedule(true, 10, new Schedule().Points);
        w.ApplyProfile(1);
        w.timer.Stop();
        Expect(w.pending.Count == 1 && w.pending[Panel.ColorPreset] == 4 && w.pausedUntil == DateTime.MinValue,
            "color only does not pause");
        w.pending.Clear();
        w.ApplyProfile(0);
        w.timer.Stop();
        Expect(w.pending[Panel.ColorPreset] == 5 && w.pending[Panel.Brightness] == 48 &&
            w.pausedUntil > DateTime.Now, "profile queues changes");
        w.pending.Clear();
        w.RestartSchedule();
        w.scheduleTimer.Stop();
        w.Click("ScheduleAction");
        var choices = w.Get<UniformGrid>("Choices");
        Expect(choices.Children.Count == 5, "pause durations");
        ((Button)choices.Children[2]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var end = w.pausedUntil;
        w.ChangeBy(-9);
        w.timer.Stop();
        Expect(Math.Abs((end - DateTime.Now).TotalMinutes - 120) < .1 && end == w.pausedUntil &&
            w.brightnessDelta == -9 && w.showIndicator, "manual input keeps timed pause");
        w.brightnessDelta = 0;
        w.Click("ScheduleAction");
        w.scheduleTimer.Stop();
        Expect(w.pausedUntil == DateTime.MinValue, "early resume");
        w.ScheduleReconnect();
        Expect(w.delay == 4 && w.reconnectAt != DateTime.MaxValue, "failed connection");
        w.ConnectionReady();
        Expect(w.delay == 2 && w.reconnectAt == DateTime.MaxValue, "connected");
        bool handled = false;
        w.DesktopEvent(IntPtr.Zero, 0x218, new IntPtr(18), IntPtr.Zero, ref handled);
        Expect(w.reconnectAt != DateTime.MaxValue && !handled, "power resume");
        var xml = XElement.Load(w.configPath);
        xml.Element("panel").Remove();
        xml.Elements("profile").Remove();
        xml.Save(w.configPath);
        var legacy = Preferences.Load(w.configPath);
        Expect(legacy.WheelStep == 2 && legacy.Indicator && legacy.Profiles.Count == 0 && legacy.Step == 5, "old settings");
        File.Delete(w.configPath);
        w.win.Close();
    }
}
