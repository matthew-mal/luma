using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

sealed class Preferences
{
    public Smart Smart = new Smart();
    public Features Next = new Features();
    public Studio Tools = new Studio();
    public Comfort Extra = new Comfort();
    public Appearance Look = new Appearance();
    public const int Activity = 64, Brightness = 128;
    public bool Automatic, NotifyProfiles = true, NotifyReturn = true;
    public int Delay = 3, NightLevel = 15;
    public Profile NightProfile;
    public readonly List<AppRule> Rules = new List<AppRule>();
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
            return ReadXml(LoadXml(path));
        }
        catch (Exception) { return new Preferences(); }
    }

    internal static XElement LoadXml(string path)
    {
        var settings = new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Prohibit,
            XmlResolver = null, IgnoreWhitespace = true, MaxCharactersInDocument = 4194304 };
        using (var stream = File.OpenRead(path))
        using (var reader = System.Xml.XmlReader.Create(stream, settings)) return XElement.Load(reader);
    }

    public static Preferences Import(string path, string id = null)
    {
        var xml = MonitorBook.Portable(LoadXml(path), id);
        if (xml.Name != "luma") throw new InvalidDataException("Выберите файл настроек Luma.");
        var p = ReadXml(xml);
        var check = p.ToXml();
        // Compare with a normalized export so that malformed values cannot silently reset settings.
        if (xml.Element("smart")==null) check.Element("smart").Remove();
        if (xml.Element("features") == null) check.Element("features").Remove();
        if (xml.Element("studio") == null) check.Element("studio").Remove();
        if (xml.Element("comfort") == null) check.Element("comfort").Remove();
        if (xml.Element("appearance") == null) check.Element("appearance").Remove();
        if (xml.Element("automation") == null) check.Element("automation").Remove();
        if (xml.Element("panel") == null) check.Element("panel").Remove();
        if (xml.Element("schedule") == null) check.Element("schedule").Remove();
        if (!XNode.DeepEquals(xml, check))
            throw new InvalidDataException("Файл повреждён или создан несовместимой версией.");
        return p;
    }

    internal static Preferences ReadXml(XElement xml)
    {
        var p = new Preferences();
        p.Look = Appearance.Read(xml.Element("appearance"));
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
            p.Hidden = Number(view, "hidden", 0, 255, 0);
            p.WheelStep = Number(view, "step", 1, 10, 2);
        }
        foreach (var item in xml.Elements("profile").Take(Profile.Limit))
        {
            var profile = Profile.Read(item);
            if (profile != null) p.Profiles.Add(profile);
        }
        p.Smart=global::Smart.Read(xml.Element("smart"));
        p.Next = Features.Read(xml.Element("features"),p.Profiles);
        var auto = xml.Element("automation");
        if (auto != null)
        {
            p.Automatic = (string)auto.Attribute("enabled") == "true";
            p.NotifyProfiles = (string)auto.Attribute("notify") != "false";
            p.NotifyReturn = (string)auto.Attribute("return") != "false";
            p.Delay = Number(auto, "delay", 1, 15, 3);
            p.NightLevel = Number(auto, "night", 0, 100, 15);
            p.NightProfile = p.Profiles.Find(x => x.Name == (string)auto.Attribute("profile"));
            foreach (var item in auto.Elements("rule").Take(AppRule.Limit))
            {
                var target = p.Profiles.Find(x => x.Name == (string)item.Attribute("profile"));
                int trigger = Number(item, "trigger", 0, 3, -1);
                if (target == null || trigger < 0) continue;
                try
                {
                    p.Rules.Add(new AppRule { App = AppRule.Normalize((string)item.Attribute("app")),
                        Disabled = (string)item.Attribute("disabled") == "true", Trigger = trigger, Target = target });
                }
                catch (ArgumentException) { }
            }
        }
        p.Tools = Studio.Read(xml.Element("studio"));
        p.Extra = Comfort.Read(xml.Element("comfort"), p.Delay);
        return p;
    }

    internal static int Number(XElement node, string key, int min, int max, int fallback)
    {
        int n;
        return int.TryParse((string)node.Attribute(key), out n) && n >= min && n <= max ? n : fallback;
    }

    internal XElement ToXml()
    {
        var xml = new XElement("luma", new XAttribute("autoHide", AutoHide),
            new XAttribute("hotkeys", KeysEnabled), new XAttribute("step", Step),
            new XAttribute("up", Brighter), new XAttribute("down", Dimmer));
        for (int i = 0; i < Levels.Length; i++) xml.Add(new XAttribute("preset" + i, Levels[i]));
        xml.Add(Plan.ToXml());
        xml.Add(new XElement("panel", new XAttribute("wheel", Wheel), new XAttribute("step", WheelStep),
            new XAttribute("indicator", Indicator), new XAttribute("position", Position), new XAttribute("hidden", Hidden)));
        xml.Add(Profiles.Select(p => p.ToXml()));
        xml.Add(new XElement("automation", new XAttribute("enabled", Automatic), new XAttribute("delay", Delay),
            new XAttribute("notify", NotifyProfiles), new XAttribute("return", NotifyReturn),
            new XAttribute("night", NightLevel), NightProfile == null ? null : new XAttribute("profile", NightProfile.Name),
            Rules.Select(r => r.ToXml())));
        xml.Add(Look.ToXml());
        xml.Add(Extra.Xml());
        xml.Add(Tools.Xml());
        xml.Add(Next.Xml());
        xml.Add(Smart.Xml());
        return xml;
    }

    public void Save(string path, MonitorBook book = null)
    {
        var xml = ToXml();
        if (book != null && book.Id != null) xml.Add(book.Xml());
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
