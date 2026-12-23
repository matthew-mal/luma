using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

sealed class Preferences
{
    public List<Profile> Profiles = new List<Profile>();
    public bool Wheel = true, Indicator = true;
    public int WheelStep = 2, Position, Hidden;
    public const int Presets = 1, ProfileBar = 2, Colors = 4, Frequency = 8, Language = 16, Clock = 32;

    public bool Visible(int section) { return (Hidden & section) == 0; }

    public Schedule Plan = new Schedule();
    public readonly int[] Levels = { 20, 48, 80 };
    public bool AutoHide = true;
    public bool KeysEnabled = true;
    public int Step = 5;
    public int Brighter = Hotkeys.Chord(3, 0x21);
    public int Dimmer = Hotkeys.Chord(3, 0x22);

    public static Preferences Load(string path)
    {
        if (!File.Exists(path)) return new Preferences();
        try
        {
            var xml = XElement.Load(path);
            var p = new Preferences();
            p.Plan = Schedule.FromXml(xml.Element("schedule"));
            for (int i = 0; i < p.Levels.Length; i++)
            {
                int n = (int)xml.Attribute("preset" + i);
                if (n >= 0 && n <= 100) p.Levels[i] = n;
            }
            p.AutoHide = (bool)xml.Attribute("autoHide");
            p.KeysEnabled = (bool)xml.Attribute("hotkeys");
            int step = (int)xml.Attribute("step");
            if (step >= 1 && step <= 20) p.Step = step;
            int up = (int)xml.Attribute("up"), down = (int)xml.Attribute("down");
            if (up != down && Hotkeys.Valid(up) && Hotkeys.Valid(down))
            {
                p.Brighter = up;
                p.Dimmer = down;
            }
            var view = xml.Element("panel");
            if (view != null)
            {
                p.Wheel = (string)view.Attribute("wheel") != "false";
                p.Indicator = (string)view.Attribute("indicator") != "false";
                p.Position = Number(view, "position", 0, 2, 0);
                p.Hidden = Number(view, "hidden", 0, 63, 0);
                p.WheelStep = Number(view, "step", 1, 10, 2);
            }
            foreach (var item in xml.Elements("profile").Take(Profile.Limit))
            {
                var profile = Profile.Read(item);
                if (profile != null) p.Profiles.Add(profile);
            }
            return p;
        }
        catch (Exception) { return new Preferences(); }
    }

    static int Number(XElement node, string key, int min, int max, int fallback)
    {
        int n;
        return int.TryParse((string)node.Attribute(key), out n) && n >= min && n <= max ? n : fallback;
    }

    public void Save(string path)
    {
        var xml = new XElement("luma", new XAttribute("autoHide", AutoHide),
            new XAttribute("hotkeys", KeysEnabled), new XAttribute("step", Step),
            new XAttribute("up", Brighter), new XAttribute("down", Dimmer));
        for (int i = 0; i < Levels.Length; i++) xml.Add(new XAttribute("preset" + i, Levels[i]));
        xml.Add(Plan.ToXml());
        xml.Add(new XElement("panel", new XAttribute("wheel", Wheel), new XAttribute("step", WheelStep),
            new XAttribute("indicator", Indicator), new XAttribute("position", Position), new XAttribute("hidden", Hidden)));
        xml.Add(Profiles.Select(p => p.ToXml()));
        string folder = Path.GetDirectoryName(path);
        Directory.CreateDirectory(folder);
        string temp = Path.Combine(folder, Path.GetRandomFileName());
        try
        {
            xml.Save(temp);
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
