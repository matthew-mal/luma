using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

partial class Luma
{
    bool studioRunning;
    AppRule videoRule;
    bool MovieActive { get { return activeRule != null && activeRule == videoRule; } }

    AppRule MatchSession(AppObservation state, bool rules)
    {
        if (state.OwnWindow && MovieActive && preferences.Tools.Video) return videoRule;
        var direct = rules ? state.Match(preferences.Rules,activeRule,preferences.Extra.Exceptions) : null;
        if (direct != null && direct.Trigger != AppRule.AnyFull) return direct;
        if (!preferences.Tools.IsVideo(state.Foreground,state.Fullscreen)) return direct;
        if (videoRule == null)
        {
            var profile = preferences.Profiles.Find(p => p.Name == preferences.Tools.VideoName);
            videoRule = new AppRule { App = "video", Trigger = AppRule.Fullscreen, Target = profile ??
                new Profile { Name = "Кино", Brightness = 35, Color = ExtendedControls ? 5 : 0 } };
        }
        return videoRule;
    }

    void StartStudio(string handoff)
    {
        studioRunning = true;
        Microsoft.Win32.SystemEvents.SessionSwitch+=OnSession;
        LoadUsage();
        LoadResources();
        RefreshStudio();
        CleanOldUpdates(handoff);
    }

    void RefreshStudio()
    {
        videoRule = null;
        RenderGroup();
        if (!studioRunning) return;
        LoadHabits();
        manualTint=false;appliedKelvin=-1;nextTint=DateTime.MinValue;
        mobileShade=-1;
        shadeOverride.Clear();
        peers.Clear();
        scanAt = cursorSince = DateTime.MinValue;
        ScanPeers(DateTime.Now);
        if (safeMode) return;
        if (keys != null && !keys.RescueBound && (preferences.Tools.Dark || preferences.Tools.Night || preferences.Tools.Clock))
        {
            const string text = "Затемнение выключено. Сочетание Ctrl+Alt+Shift+F11 занято.";
            LogEvent(text);
            if (tray != null) tray.ShowBalloonTip(4500,"Luma",text,System.Windows.Forms.ToolTipIcon.Warning);
        }
        if (!(LiveScene==null?preferences.Tools.Breaks:LiveScene.Rest) && !breakPreview) { CloseBreak(); focusedSeconds = 0; }
    }

    void StudioTick(DateTime now)
    {
        if (!studioRunning || closing || installing) return;
        WatchHealth(now);
        if (remote!=null && DateTime.UtcNow>=remote.Deadline)
        {
            StopPhone();
            if (editing && activeTab=="Mobile") ShowPhone();
        }
        RefreshClients();
        ControlTick(now);
        if (Suspended) return;
        ScanPeers(now);
        FollowCursor(now);
        DrawShades(now);
        RunBackground(now);
        TickBreak(now);
        TrackUsage(now);
        AdaptTick(now);
    }

    void StopStudio()
    {
        Microsoft.Win32.SystemEvents.SessionSwitch-=OnSession;
        studioRunning = false;
        groupTimer.Stop();
        Emergency();
        CloseRing();
        CloseBreak();
        SaveSample();
        SaveUsage();
        SaveResources();
        StopPhone();
    }

    // Only the handoff's GUID-named staging files. Never remove the rollback slot.
    internal static bool OldUpdate(string file, string exe, DateTime modified, DateTime now)
    {
        if (!file.StartsWith(exe + ".", StringComparison.OrdinalIgnoreCase) || modified >= now.AddDays(-7)) return false;
        string[] parts = file.Substring(exe.Length+1).Split('.');
        Guid token;
        return parts.Length == 2 && Guid.TryParseExact(parts[0],"N",out token) &&
            (parts[1] == "new" || parts[1] == "bak");
    }

    async void CleanOldUpdates(string handoff)
    {
        try
        {
            await Task.Run(() =>
            {
                foreach (var path in Directory.EnumerateFiles(Path.GetDirectoryName(exePath), Path.GetFileName(exePath) + ".*"))
                {
                    if (!string.Equals(path,exePath + "." + handoff + ".bak",StringComparison.OrdinalIgnoreCase) &&
                        OldUpdate(path,exePath,File.GetLastWriteTimeUtc(path),DateTime.UtcNow) &&
                        (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0) File.Delete(path);
                }
            });
        }
        catch (Exception) { LogEvent("Не удалось очистить старые файлы обновления"); }
    }
}
