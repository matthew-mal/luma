using System;
using System.Linq;
using System.Xml.Linq;

sealed class Comfort
{
    public bool Idle, ProtectFull = true, Quiet, Status = true, Details = true;
    public string Exceptions = "", KeepBright = "";
    public int ExitDelay = 3, Minutes = 5, Minimum = 10, Seconds = 10;
    public int Style, Scale = 100, Opacity = 100, Duration = 15, X = -1, Y = -1, Hours = 12;

    public static string Names(string value)
    {
        return string.Join(", ", value.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Where(s => s.Trim() != "").Select(s => AppRule.Normalize(s) + ".exe").Distinct(StringComparer.OrdinalIgnoreCase));
    }

    public static bool Contains(string names, string app)
    {
        return names.Split(',').Any(n => n.Trim().Equals(app + ".exe", StringComparison.OrdinalIgnoreCase));
    }

    public XElement Xml()
    {
        return new XElement("comfort", new XAttribute("exit", ExitDelay), new XAttribute("quiet", Quiet),
            new XAttribute("exclude", Exceptions), new XAttribute("idle", Idle), new XAttribute("fullscreen", ProtectFull),
            new XAttribute("keep", KeepBright), new XAttribute("minutes", Minutes), new XAttribute("level", Minimum),
            new XAttribute("seconds", Seconds), new XAttribute("status", Status), new XAttribute("details", Details),
            new XAttribute("style", Style), new XAttribute("scale", Scale), new XAttribute("opacity", Opacity),
            new XAttribute("duration", Duration), new XAttribute("x", X), new XAttribute("y", Y), new XAttribute("hours", Hours));
    }

    public static Comfort Read(XElement e, int delay)
    {
        if (e == null) return new Comfort { ExitDelay = delay };
        Func<string,int,int,int> read = (key,min,max) => Preferences.Number(e, key, min, max, min);
        int hours = read("hours",0,168);
        return new Comfort {
            ExitDelay = read("exit",1,60), Quiet = (bool)e.Attribute("quiet"), Exceptions = (string)e.Attribute("exclude") ?? "",
            Idle = (bool)e.Attribute("idle"), ProtectFull = (bool)e.Attribute("fullscreen"), KeepBright = (string)e.Attribute("keep") ?? "",
            Minutes = read("minutes",1,60), Minimum = read("level",0,100), Seconds = read("seconds",0,60),
            Status = (bool)e.Attribute("status"), Details = (bool)e.Attribute("details"), Style = read("style",0,2),
            Scale = read("scale",60,180), Opacity = read("opacity",30,100), Duration = read("duration",5,100),
            X = read("x",-1,10000), Y = read("y",-1,10000),
            Hours = new[] {0,1,6,12,24,168}.Contains(hours) ? hours : 12
        };
    }
}
