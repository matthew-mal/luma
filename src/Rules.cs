using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Xml.Linq;

sealed class AppRule
{
    public const int Limit = 24;
    public const int Running = 0, Active = 1, Fullscreen = 2;
    public static readonly string[] Labels = { "Запущено", "В фокусе", "Весь экран" };
    public string App;
    public int Trigger;
    public Profile Target;

    public static string Normalize(string app)
    {
        app = (app ?? "").Trim();
        if (app.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) app = app.Substring(0, app.Length - 4);
        if (app.Length == 0 || app.Length > 120 || app.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            app == "." || app == ".." || app.Equals("Luma", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Введите имя программы, например cs2.exe.");
        return app;
    }

    public XElement ToXml()
    {
        return new XElement("rule", new XAttribute("app", App), new XAttribute("trigger", Trigger),
            new XAttribute("profile", Target.Name));
    }
}

// One observation per second, only when rules exist. No paths or window titles are collected.
sealed class AppObservation
{
    public readonly HashSet<string> Running = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public string Foreground;
    public bool Fullscreen, OwnWindow;

    [StructLayout(LayoutKind.Sequential)]
    struct Rect { public int left, top, right, bottom; }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int id);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Rect bounds);

    public static AppObservation Read()
    {
        var result = new AppObservation();
        var window = GetForegroundWindow();
        int id;
        GetWindowThreadProcessId(window, out id);
        int session;
        using (var current = Process.GetCurrentProcess())
        {
            session = current.SessionId;
            result.OwnWindow = current.Id == id;
        }
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.SessionId != session) continue;
                    string name = process.ProcessName;
                    result.Running.Add(name);
                    if (process.Id == id) result.Foreground = name;
                }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }
        }
        Rect r;
        if (window != IntPtr.Zero && GetWindowRect(window, out r))
        {
            var area = Screen.FromHandle(window).Bounds;
            result.Fullscreen = r.left <= area.Left && r.top <= area.Top &&
                r.right >= area.Right && r.bottom >= area.Bottom;
        }
        return result;
    }

    public AppRule Match(List<AppRule> rules, AppRule previous)
    {
        if (OwnWindow && previous != null && rules.Contains(previous) && Running.Contains(previous.App))
            return previous;
        return rules.Where(r => r.Trigger == AppRule.Running ? Running.Contains(r.App) :
            string.Equals(r.App, Foreground, StringComparison.OrdinalIgnoreCase) &&
            (r.Trigger != AppRule.Fullscreen || Fullscreen))
            .OrderByDescending(r => r.Trigger).FirstOrDefault();
    }
}

sealed class RuleDelay
{
    AppRule candidate;
    DateTime since;
    public bool Stable(AppRule next, DateTime now, int seconds)
    {
        if (candidate != next || now < since)
        {
            candidate = next;
            since = now;
        }
        return (now - since).TotalSeconds >= seconds;
    }
}
