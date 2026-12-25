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
    public const int Running = 0, Active = 1, Fullscreen = 2, AnyFull = 3;
    public bool Disabled;
    public static readonly string[] Labels = { "Запущено", "В фокусе", "Весь экран", "Любое на весь экран" };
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
            new XAttribute("profile", Target.Name), Disabled ? new XAttribute("disabled", true) : null);
    }
}

// Observe only while a feature needs process names. No paths or window titles are collected.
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

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder buffer, int count);

    public static bool IsFull()
    {
        var window = GetForegroundWindow();
        Rect r;
        if (window == IntPtr.Zero || !GetWindowRect(window, out r)) return false;
        var name = new System.Text.StringBuilder(80);
        GetClassName(window, name, name.Capacity);
        if (name.ToString() == "Progman" || name.ToString() == "WorkerW") return false;
        var area = Screen.FromHandle(window).Bounds;
        return r.left <= area.Left && r.top <= area.Top && r.right >= area.Right && r.bottom >= area.Bottom;
    }

    public static AppObservation Read(bool all = true)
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
        if (!all)
        {
            if (id > 0)
            {
                try { using (var app = Process.GetProcessById(id)) result.Foreground = app.ProcessName; }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }
        }
        else foreach (var process in Process.GetProcesses())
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
        result.Fullscreen = window == GetForegroundWindow() && IsFull();
        return result;
    }

    public bool Game(string exceptions)
    {
        return !OwnWindow && Fullscreen && !string.IsNullOrEmpty(Foreground) &&
            !Comfort.Contains("explorer.exe, ShellExperienceHost.exe, LockApp.exe, SearchHost.exe, StartMenuExperienceHost.exe", Foreground)
            && !Comfort.Contains(exceptions, Foreground);
    }

    public AppRule Match(List<AppRule> rules, AppRule previous, string exceptions = "")
    {
        if (OwnWindow && previous != null && !previous.Disabled && rules.Contains(previous) &&
            (previous.Trigger == AppRule.AnyFull || Running.Contains(previous.App))) return previous;
        return rules.Where(r => !r.Disabled && (r.Trigger == AppRule.AnyFull ? Game(exceptions) :
            r.Trigger == AppRule.Running ? Running.Contains(r.App) :
            string.Equals(r.App, Foreground, StringComparison.OrdinalIgnoreCase) &&
            (r.Trigger != AppRule.Fullscreen || Fullscreen)))
            .OrderByDescending(r => r.Trigger == AppRule.AnyFull ? -1 : r.Trigger).FirstOrDefault();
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
