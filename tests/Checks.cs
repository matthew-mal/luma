using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

partial class Luma
{
    // Exercise the real bindings without opening a monitor or sending DDC commands.
    public static bool CheckWidget()
    {
        var widget = new Luma();
        widget.Setup();
        widget.Apply(Panel.Brightness, 48);
        widget.Apply(Panel.ColorPreset, Panel.ColorCommand(6));
        widget.Apply(Panel.OsdLanguage, 9);
        widget.TogglePicker(Picker.Language);
        bool ok = widget.Get<TextBlock>("LightValue").Text == "48%"
            && widget.colors[5].FontWeight == FontWeights.SemiBold
            && widget.Get<Button>("Language").Content.ToString().Contains("Русский")
            && widget.Get<System.Windows.Controls.Primitives.UniformGrid>("Choices").Children.Count == Panel.Languages.Count
            && widget.pending.Count == 0;
        widget.win.Close();
        return ok;
    }
}

static class Checks
{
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
        string app = Path.Combine(root, "App");
        string programs = Directory.CreateDirectory(Path.Combine(root, "Programs")).FullName;
        string startup = Directory.CreateDirectory(Path.Combine(root, "Startup")).FullName;
        string link = Path.Combine(startup, "Luma.lnk");
        string exe = Path.Combine(app, "Luma.exe");
        Setup.Install(app, programs, startup, true);
        Assert(File.ReadAllBytes(exe).SequenceEqual(File.ReadAllBytes(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Luma.exe"))), "Binary mismatch");
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
        dynamic shortcut = shell.CreateShortcut(link);
        Assert(Setup.SamePath((string)shortcut.TargetPath, exe) && (string)shortcut.Arguments == "--tray", "Invalid startup shortcut");
        Setup.Install(app, programs, startup, false);
        Assert(!File.Exists(link) && File.Exists(Path.Combine(programs, "Luma.lnk")), "Invalid optional startup");
        File.Delete(exe);
        File.Delete(Path.Combine(programs, "Luma.lnk"));
        foreach (string dir in new[] { app, programs, startup, root })
            Directory.Delete(dir);
        Console.WriteLine("OK: presets, language codes, XAML, install, upgrade, startup");
    }
}
