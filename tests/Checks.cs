using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

partial class Luma
{
    public Luma() { }

    Luma(string folder)
    {
        configPath = Path.Combine(folder, "settings.xml");
        startupFolder = folder;
    }

    public static bool CheckSettings(string folder)
    {
        var w = new Luma(folder);
        w.Setup();
        w.Apply(Panel.Brightness, 48);
        w.Enable(true);
        if (!w.ShouldAutoHide()) return false;
        w.win.Topmost = true;
        if (w.ShouldAutoHide()) return false;
        w.win.Topmost = false;
        w.ToggleSettings();
        if (w.ShouldAutoHide()) return false;
        w.levelEditors[0].Value = 15;
        w.CloseSettings();
        if (w.preferences.Levels[0] != 20) return false;
        w.ToggleSettings();
        w.brighter = w.dimmer;
        w.SaveSettings();
        if (!w.editing || File.Exists(w.configPath)) return false;
        w.brighter = Hotkeys.Chord(6, 0x55);
        w.Get<Slider>("Step").Value = 7;
        w.Get<CheckBox>("AutoHide").IsChecked = false;
        w.Get<CheckBox>("StartAtLogin").IsChecked = true;
        w.levelEditors[0].Value = 12;
        w.levelEditors[2].Value = 100;
        w.SaveSettings();
        if (w.editing || w.ShouldAutoHide() || w.pending.Count != 0 ||
            !Shortcuts.StartupEnabled(folder, w.exePath)) return false;
        Preferences saved = Preferences.Load(w.configPath);
        if (saved.AutoHide || saved.Brighter != w.brighter || saved.Step != 7 ||
            !saved.Levels.SequenceEqual(new[] { 12, 48, 100 })) return false;
        w.HotkeyPressed(1);
        w.HotkeyPressed(1);
        if (w.brightnessDelta != 14) return false;
        w.Get<Button>("Night").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        w.timer.Stop();
        if (w.pending[Panel.Brightness] != 12 || w.brightnessDelta != 0) return false;
        w.pending.Clear();
        w.ToggleSettings();
        w.Get<CheckBox>("StartAtLogin").IsChecked = false;
        w.Get<CheckBox>("UseKeys").IsChecked = false;
        w.SaveSettings();
        w.HotkeyPressed(-1);
        if (w.editing || w.brightnessDelta != 0 || Preferences.Load(w.configPath).KeysEnabled ||
            Shortcuts.StartupEnabled(folder, w.exePath)) return false;
        File.WriteAllText(w.configPath, "<broken");
        if (Preferences.Load(w.configPath).Step != 5) return false;
        File.Delete(w.configPath);
        w.win.Close();
        return true;
    }

    static void Scroll(UIElement target, int delta)
    {
        target.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, delta)
        {
            RoutedEvent = Mouse.PreviewMouseWheelEvent
        });
    }

    bool CheckBrightnessWheel()
    {
        Enable(true);
        var value = Get<TextBlock>("LightValue");
        try
        {
            Scroll(value, 120);
            if (value.Text != "50%" || pending[Panel.Brightness] != 50) return false;
            Scroll(light, -120);
            if (value.Text != "48%") return false;
            Apply(Panel.Brightness, 99);
            Scroll(Get<Grid>("BrightnessRow"), 120);
            if (light.Value != 100) return false;
            Apply(Panel.Brightness, 1);
            Scroll(value, -120);
            if (light.Value != 0) return false;
            Apply(Panel.Brightness, -1);
            Scroll(value, 120);
            return light.Value == 0 && value.Text == "—";
        }
        finally
        {
            timer.Stop();
            pending.Clear();
        }
    }

    // Exercise the real bindings without opening a monitor or sending DDC commands.
    public static bool CheckWidget()
    {
        var widget = new Luma();
        widget.Setup();
        using (var menu = new System.Windows.Forms.ContextMenuStrip())
        {
            widget.SetupUpdates(menu);
            widget.available = new Version(1, 2, 1, 0);
            widget.RenderUpdates(null);
            if (widget.updateButton.Content.ToString() != "Обновить до 1.2.1" ||
                menu.Items[0].Text != widget.updateButton.Content.ToString()) return false;
        }
        widget.Apply(Panel.Brightness, 48);
        widget.Apply(Panel.ColorPreset, Panel.ColorCommand(6));
        widget.Apply(Panel.OsdLanguage, 9);
        widget.TogglePicker(Picker.Language);
        bool ok = widget.Get<TextBlock>("LightValue").Text == "48%"
            && widget.colors[5].FontWeight == FontWeights.SemiBold
            && widget.Get<Button>("Language").Content.ToString().Contains("Русский")
            && widget.Get<System.Windows.Controls.Primitives.UniformGrid>("Choices").Children.Count == Panel.Languages.Count
            && widget.pending.Count == 0 && widget.CheckBrightnessWheel();
        widget.win.Close();
        return ok;
    }
}

static class Checks
{
    static void Reject(Action operation)
    {
        try { operation(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Accepted invalid update");
    }

    static void CheckUpdates(string folder)
    {
        const string prefix = "https://github.com/matthew-mal/luma/releases/tag/";
        Assert(Releases.ParseTag(prefix + "v1.10.0") > Releases.ParseTag(prefix + "v1.9.9"), "Version order");
        Reject(() => Releases.ParseTag(prefix + "v2.0.0-beta"));
        Reject(() => Releases.ParseTag("https://example.com/releases/tag/v2.0.0"));
        const string hash = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
        byte[] abc = { 97, 98, 99 };
        Releases.Verify(abc, hash + "  Luma.exe\r\n");
        Reject(() => Releases.Verify(abc, hash + "  Luma-Setup.exe"));
        Reject(() => Releases.Verify(new byte[0], hash + "  Luma.exe"));
        string target = Path.Combine(folder, "running");
        string next = Path.Combine(folder, "new");
        string backup = Path.Combine(folder, "backup");
        File.WriteAllText(target, "old");
        File.WriteAllText(next, "new");
        Reject(() => UpdateInstaller.Swap(target, next, backup, delegate { throw new InvalidDataException(); }));
        Assert(File.ReadAllText(target) == "old" && File.Exists(next), "Rollback failed");
        UpdateInstaller.Swap(target, next, backup, delegate { });
        Assert(File.ReadAllText(target) == "new" && File.ReadAllText(backup) == "old", "Swap failed");
        File.Delete(target);
        File.Delete(backup);
    }

    static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    [STAThread]
    static void Main()
    {
        int[] replies = { 8, 6, 5, 1 };
        int[] commands = { 4, 5, 8, 11 };
        for (int i = 0; i < replies.Length; i++)
            Assert(Panel.ColorCommand(replies[i]) == commands[i], "Wrong preset mapping");
        Assert(!commands.Contains(Panel.ColorCommand(4)) && Panel.ColorCommand(-1) == -1, "Unexpected preset");
        Assert(Panel.Languages[9] == "Русский" && Panel.Languages[2] == "English", "OSD codes");
        Assert(Luma.CheckWidget(), "Widget state does not match monitor values");

        string root = Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Guid.NewGuid().ToString("N"))).FullName;
        Assert(Luma.CheckSettings(root), "Settings and shortcut persistence");
        Luma.CheckSchedule(root);
        Luma.CheckFeatures(root);
        Luma.CheckAutomation(root);
        Luma.CheckSmart(root);
        Luma.CheckMonitors(root);
        Luma.CheckStudio(root);
        Luma.CheckNext(root);
        Luma.CheckSmartControl(root);
        Luma.CheckAppearance(root);
        Assert(Hotkeys.Valid(Hotkeys.Chord(3, 0x21)) && !Hotkeys.Valid(0x21) &&
            !Hotkeys.Valid(Hotkeys.Chord(3, 0x7b)), "Invalid shortcut validation");
        string app = Path.Combine(root, "App");
        CheckUpdates(root);
        string programs = Directory.CreateDirectory(Path.Combine(root, "Programs")).FullName;
        string startup = Directory.CreateDirectory(Path.Combine(root, "Startup")).FullName;
        string link = Path.Combine(startup, "Luma.lnk");
        string exe = Path.Combine(app, "Luma.exe");
        Setup.Install(app, programs, startup, true);
        Assert(File.ReadAllBytes(exe).SequenceEqual(File.ReadAllBytes(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Luma.exe"))), "Binary mismatch");
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
        dynamic shortcut = shell.CreateShortcut(link);
        Assert(Shortcuts.SamePath((string)shortcut.TargetPath, exe) && (string)shortcut.Arguments == "--tray", "Invalid startup shortcut");
        Setup.Install(app, programs, startup, false);
        Assert(!File.Exists(link) && File.Exists(Path.Combine(programs, "Luma.lnk")), "Invalid optional startup");
        File.Delete(exe);
        File.Delete(Path.Combine(programs, "Luma.lnk"));
        foreach (string dir in new[] { app, programs, startup, root })
            Directory.Delete(dir);
        Console.WriteLine("OK: groups, shading, hardware limits, radial, cinema, breaks, statistics, update cleanup, screen identities, migration, switching, portable XML, per-screen approvals, VCP scaling and isolation, solar, idle, fullscreen, timed profiles, rollback settings, themes, preview, panel modes, order, mouse, tray icons, legacy XML, app rules, restoration, night, weekly schedule, colors, import, backups, profiles, tray wheel, indicator, layout, release notes, reconnect, schedule, fades, pause, recovery, preferences, hotkeys, auto-hide, presets, languages, XAML, install, startup, releases, SHA-256, swap, rollback");
    }
}
