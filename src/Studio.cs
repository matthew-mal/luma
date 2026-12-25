using System;
using System.Linq;
using System.Xml.Linq;

// Optional settings introduced in 1.9. Persist only simple, validated data.
sealed class Studio
{
    public int Group, Offset, Shade = 30, Start = 1320, End = 420, Work = 50, Rest = 5;
    public bool Follow, Background, Dark, Night, Clock, Video, Browsers, Breaks, SkipFull = true, Stats, Ring;
    public string Players = "vlc.exe, mpv.exe, mpc-hc64.exe, PotPlayerMini64.exe, Video.UI.exe, Microsoft.Media.Player.exe";
    public string BrowserList = "chrome.exe, msedge.exe, firefox.exe, brave.exe, opera.exe";
    public string Except = "";
    public string VideoName = "";
    public int Key = Hotkeys.Chord(3, 0x4c);
    public string[] Actions = { "Яркость", "Ярче", "Профили", "Настройки", "Темнее", "Ночной" };

    public static readonly string[] Commands = { "Яркость", "Ярче", "Темнее", "Ночной", "Профили", "Настройки", "Экраны", "Затемнение", "Перерыв", "Расписание" };

    public bool IsVideo(string app, bool full)
    {
        return Video && full && !string.IsNullOrEmpty(app) && (Comfort.Contains(Players, app) ||
            Browsers && Comfort.Contains(BrowserList, app));
    }

    public int Darkness(DateTime now, bool night)
    {
        int minute = now.Hour * 60 + now.Minute;
        bool active = Start < End ? minute >= Start && minute < End : Start > End && (minute >= Start || minute < End);
        return Dark || Night && night || Clock && active ? Shade : 0;
    }

    public void CopyGlobal(Studio source)
    {
        Follow = source.Follow;
        Breaks = source.Breaks;
        SkipFull = source.SkipFull;
        Work = source.Work;
        Rest = source.Rest;
        Except = source.Except;
        Stats = source.Stats;
    }

    public XElement Xml()
    {
        return new XElement("studio", new XAttribute("group", Group), new XAttribute("offset", Offset),
            new XAttribute("follow", Follow), new XAttribute("background", Background),
            new XAttribute("dark", Dark), new XAttribute("shade", Shade), new XAttribute("night", Night),
            new XAttribute("clock", Clock), new XAttribute("start", Start), new XAttribute("end", End),
            new XAttribute("video", Video), new XAttribute("videoName", VideoName),
            new XAttribute("players", Players), new XAttribute("browsers", Browsers), new XAttribute("browserList", BrowserList),
            new XAttribute("breaks", Breaks), new XAttribute("work", Work), new XAttribute("rest", Rest),
            new XAttribute("skip", SkipFull), new XAttribute("except", Except), new XAttribute("stats", Stats),
            new XAttribute("ring", Ring), new XAttribute("key", Key),
            Actions.Select(action => new XElement("action", action)));
    }

    public static Studio Read(XElement x)
    {
        var s = new Studio();
        if (x == null) return s;
        s.Group = Preferences.Number(x, "group", 0, 5, 0);
        s.Offset = Preferences.Number(x, "offset", -50, 50, 0);
        s.Follow = (string)x.Attribute("follow") == "true";
        s.Background = (string)x.Attribute("background") == "true";
        s.Dark = (string)x.Attribute("dark") == "true";
        s.Shade = Preferences.Number(x, "shade", 0, 80, 30);
        s.Night = (string)x.Attribute("night") == "true";
        s.Clock = (string)x.Attribute("clock") == "true";
        s.Start = Preferences.Number(x, "start", 0, 1439, 1320);
        s.End = Preferences.Number(x, "end", 0, 1439, 420);
        s.Video = (string)x.Attribute("video") == "true";
        s.VideoName = (string)x.Attribute("videoName") ?? "";
        s.Players = (string)x.Attribute("players") ?? s.Players;
        s.Browsers = (string)x.Attribute("browsers") == "true";
        s.BrowserList = (string)x.Attribute("browserList") ?? s.BrowserList;
        s.Breaks = (string)x.Attribute("breaks") == "true";
        s.Work = Preferences.Number(x, "work", 1, 120, 50);
        s.Rest = Preferences.Number(x, "rest", 1, 30, 5);
        s.SkipFull = (string)x.Attribute("skip") != "false";
        s.Except = (string)x.Attribute("except") ?? "";
        s.Stats = (string)x.Attribute("stats") == "true";
        s.Ring = (string)x.Attribute("ring") == "true";
        int key = Preferences.Number(x, "key", 0, int.MaxValue, 0);
        if (Hotkeys.Valid(key)) s.Key = key;
        var actions = x.Elements("action").Select(a => a.Value).ToArray();
        if (actions.Length == 6 && actions.All(a => Commands.Contains(a) || a.StartsWith("@") && a.Length <= 21))
            s.Actions = actions;
        return s;
    }
}
