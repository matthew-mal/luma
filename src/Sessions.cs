using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

partial class Luma
{
    // One baseline for the entire chain of application and night overrides.
    Profile temporary, activeOverride, manualProfile, queuedProfile;
    AppRule activeRule, ignoredRule, beforeNight;
    bool nightOn, observing, changingMode, closing;
    string modeWarning;
    DateTime retryRule;
    RuleDelay ruleDelay = new RuleDelay();

    bool ModeBusy()
    {
        return beforeIdle >= 0 || editing || installing || closing || trial != 0 || busy || brightnessDelta != 0 ||
            pending.Count != 0 || light.IsMouseCaptureWithin;
    }

    async void CheckRules(DateTime now)
    {
        if (hold != null || nightOn || observing || ModeBusy() || now < retryRule) return;
        var options = preferences;
        bool rules = options.Automatic && options.Rules.Any(r => !r.Disabled);
        if (!rules && !options.Tools.Video && activeRule == null) return;
        observing = true;
        try
        {
            AppRule next = null;
            if (rules || options.Tools.Video)
            {
                bool all = rules && (activeRule != null || options.Rules.Any(r => !r.Disabled && r.Trigger == AppRule.Running));
                var state = await Task.Run(() => AppObservation.Read(all));
                if (options != preferences || hold != null || nightOn || ModeBusy()) return;
                next = MatchSession(state, rules);
            }
            int wait = activeRule == null ? options.Delay : next == null ? options.Extra.ExitDelay :
                Math.Max(options.Delay, options.Extra.ExitDelay);
            if (!ruleDelay.Stable(next, now, wait)) return;
            if (next != ignoredRule) ignoredRule = null;
            else if (next != null) return;
            if (next != activeRule) ChangeTemporary(next, false);
            else if (next == null && modeWarning != null) modeWarning = null;
        }
        catch (Exception) { retryRule = now.AddSeconds(10); }
        finally { observing = false; }
    }

    string ModeFile { get { return Path.Combine(Path.GetDirectoryName(configPath), monitors.Id == null || monitors.LegacyRates ? "confirmed-modes.txt" :
            "confirmed-" + MonitorTarget.Key(monitors.Id) + ".txt"); } }

    void RememberMode(string resolution, int hz)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ModeFile));
            if (!Approved(resolution, hz)) File.AppendAllText(ModeFile, resolution + " " + hz + Environment.NewLine);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    bool Approved(string resolution, int hz)
    {
        return File.Exists(ModeFile) && File.ReadLines(ModeFile).Contains(resolution + " " + hz);
    }

    static int WriteChecked(Panel m, byte id, int value)
    {
        if (!m.Write(id, value)) throw new IOException("Монитор отклонил команду.");
        Thread.Sleep(id == Panel.Brightness ? 65 : 230);
        int result = Read(m, id);
        if (result != value && id != Panel.Brightness)
        {
            Thread.Sleep(260);
            result = Read(m, id);
        }
        if (result < 0 || result != m.Expected(id, value)) throw new IOException("Монитор не подтвердил изменение.");
        return result;
    }

    sealed class Transition
    {
        public Profile Baseline, Applied, Actual;
        public Rates Modes;
        public string Warning;
    }

    // Only restore controls touched by a previous override. A missing value means "leave alone".
    static Profile Combine(Profile baseline, Profile previous, Profile next)
    {
        var desired = next == null ? new Profile() : next.Copy();
        if (previous != null)
        {
            if (desired.Brightness < 0 && previous.Brightness >= 0) desired.Brightness = baseline.Brightness;
            if (desired.Color == 0 && previous.Color != 0) desired.Color = baseline.Color;
            if (desired.Hz == 0 && previous.Hz != 0) desired.Hz = baseline.Hz;
        }
        return desired;
    }

    Transition SwitchHardware(Profile next)
    {
        var current = new Profile();
        Rates modes = null;
        using (var panel = new Panel(selectedMonitor))
        {
            current.Brightness = Read(panel, Panel.Brightness);
            current.Color = Read(panel, Panel.ColorPreset);
            try { modes = new Rates(panel); current.Hz = modes.Current; }
            catch (Exception) { }
        }
        var baseline = temporary ?? current.Copy();
        var applied = next == null ? null : next.Copy();
        if (applied != null && !ExtendedControls)
        {
            applied.Color = 0;
            if (applied.Brightness < 0 && applied.Hz == 0)
                throw new InvalidOperationException("Этот монитор не поддерживает профиль только с цветом.");
        }
        string warning = null;
        if (applied != null && applied.Hz != 0 && applied.Hz != current.Hz &&
            (modes == null || baseline.Hz == 0 || !modes.Options.Contains(applied.Hz) || !Approved(modes.Resolution, applied.Hz)))
        {
            warning = applied.Hz + " Гц пропущено. Сначала подтвердите частоту вручную.";
            if (applied.Color == 0 && applied.Brightness < 0)
                throw new InvalidOperationException(warning);
            applied.Hz = 0;
        }
        var desired = Combine(baseline, activeOverride, applied);
        bool hz = desired.Hz != 0 && desired.Hz != current.Hz;
        bool tone = desired.Color != 0 && desired.Color != current.Color;
        bool lightChange = desired.Brightness >= 0 && desired.Brightness != current.Brightness;
        if (lightChange && (baseline.Brightness < 0 || current.Brightness < 0) ||
            tone && (!colors.ContainsKey(baseline.Color) || !colors.ContainsKey(current.Color)))
            throw new IOException("Не удалось сохранить исходные настройки монитора.");
        bool switched = false, writing = false;
        try
        {
            if (hz)
            {
                if (modes == null) throw new IOException("Частота недоступна.");
                modes.TryRate(desired.Hz);
                switched = true;
                Thread.Sleep(450);
                if (!modes.Matches(desired.Hz)) throw new IOException("Частота не подтверждена.");
            }
            if (tone || lightChange)
            {
                using (var panel = new Panel(selectedMonitor))
                {
                    writing = true;
                    if (tone) WriteChecked(panel, Panel.ColorPreset, desired.Color);
                    if (lightChange || tone && desired.Brightness >= 0)
                        desired.Brightness = WriteChecked(panel, Panel.Brightness, desired.Brightness);
                }
            }
        }
        catch
        {
            if (switched) try { modes.Restore(); } catch (Exception) { }
            if (writing)
            {
                try
                {
                    using (var panel = new Panel(selectedMonitor))
                    {
                        if (tone) panel.Write(Panel.ColorPreset, current.Color);
                        if (lightChange) panel.Write(Panel.Brightness, current.Brightness);
                    }
                }
                catch (Exception) { }
            }
            throw;
        }
        if (hz)
        {
            try { using (var panel = new Panel(selectedMonitor)) modes = new Rates(panel); }
            catch (Exception) { modes = null; }
        }
        if (desired.Brightness >= 0) current.Brightness = desired.Brightness;
        if (desired.Color != 0) current.Color = desired.Color;
        return new Transition { Baseline = baseline, Applied = applied, Actual = current, Modes = modes, Warning = warning };
    }

    async void DismissRule()
    {
        if (ModeBusy()) return;
        var current = activeRule;
        if (await SwitchMode(null, null, false)) ignoredRule = current;
    }

    async void ChangeTemporary(AppRule rule, bool night)
    {
        if (ModeBusy()) return;
        if (nightOn && !night && beforeNight != null && preferences.Automatic)
        {
            try
            {
                var state = await Task.Run(() => AppObservation.Read());
                if (ModeBusy() || !nightOn) return;
                rule = state.Match(preferences.Rules, beforeNight, preferences.Extra.Exceptions);
            }
            catch (Exception) { rule = null; }
        }
        var target = night ? preferences.NightProfile ?? new Profile { Name = "Ночной режим",
            Brightness = preferences.NightLevel, Color = 4 } : rule == null ? null : rule.Target;
        await SwitchMode(target, rule, night);
    }

    async Task<bool> SwitchMode(Profile target, AppRule rule, bool night,
        Func<Profile, Task<Transition>> apply = null)
    {
        changingMode = busy = true;
        scheduleGeneration++;
        ClosePicker();
        Enable(false);
        Get<Button>("Settings").IsEnabled = false;
        try
        {
            var change = await (apply == null ? Task.Run(() => SwitchHardware(target)) : apply(target));
            temporary = target == null ? null : change.Baseline;
            activeOverride = change.Applied;
            if (night && !nightOn) beforeNight = activeRule;
            else if (!night) beforeNight = null;
            hold = starting;
            activeRule = rule;
            if (rule != null) CountSwitch();
            LogEvent(target == null ? "Возврат настроек" : night ? "Ночной режим" : hold != null ? "Временный профиль" : "Автопрофиль");
            nightOn = night;
            modeWarning = change.Warning;
            rates = change.Modes;
            ShowRates();
            Apply(Panel.Brightness, change.Actual.Brightness);
            Apply(Panel.ColorPreset, change.Actual.Color);
            fade = null;
            lastTick = retryAt = retryRule = DateTime.MinValue;
            if (target == null && pausedUntil <= DateTime.Now && preferences.Plan.Enabled) manualProfile = null;
            RenderMode();
            ShowScheduleState(DateTime.Now);
            if (!closing && !installing)
            {
                if (target != null && preferences.NotifyProfiles)
                    NotifyMode(target.Name, Reason() + ModeDetails(change.Applied));
                if (target == null && preferences.NotifyReturn)
                    NotifyMode("Настройки восстановлены", Reason());
            }
            return true;
        }
        catch (Exception e)
        {
            retryRule = DateTime.Now.AddSeconds(15);
            modeWarning = "Не удалось переключить режим. " + e.Message;
            ScheduleReconnect();
            return false;
        }
        finally
        {
            busy = changingMode = false;
            Get<Button>("Settings").IsEnabled = true;
            Enable(!installing);
            Status(Connected(), modeWarning);
            if (refreshWhenIdle && win.IsVisible && !closing) Refresh();
        }
    }

    async Task ReleaseTemporary()
    {
        if (!await SwitchMode(null, null, false))
            throw new InvalidDataException("Сначала восстановите связь с монитором и выключите временный режим.");
    }

    async void ExitWidget(Application app)
    {
        if (closing) return;
        closing = true;
        while (busy || backgroundBusy) await Task.Delay(60);
        try { await RestoreIdle(); } catch (Exception) { LogEvent("Не удалось вернуть яркость"); }
        if (temporary != null) await SwitchMode(null, null, false);
        app.Shutdown();
    }

    string Reason()
    {
        if (hold != null) return hold.Label(DateTime.Now);
        if (activeRule != null && activeRule == videoRule) return "Кино · на весь экран";
        if (activeRule != null && activeRule.Trigger == AppRule.AnyFull) return "Полноэкранное приложение";
        if (nightOn) return "Ночной режим · вручную";
        if (activeRule != null) return activeRule.App + ".exe · " + AppRule.Labels[activeRule.Trigger];
        if (manualProfile != null) return "Профиль выбран вручную";
        return !preferences.Plan.Enabled ? "Расписание выключено" :
            pausedUntil > DateTime.Now ? "Расписание на паузе" : "По местному времени";
    }

    void RenderMode()
    {
        var profile = activeOverride ?? manualProfile;
        var label = Get<TextBlock>("ActiveProfile");
        label.Text = profile != null ? profile.Name : preferences.Plan.Enabled && pausedUntil <= DateTime.Now ?
            "По расписанию" : "Ручной режим";
        label.ToolTip = label.Text;
        var reason = Get<TextBlock>("ActiveReason");
        reason.Text = Reason();
        reason.ToolTip = reason.Text;
        var button = Get<Button>("NightMode");
        button.Content = nightOn ? "☾  Вернуть" : "☾  Ночной";
        button.Background = Paint(nightOn ? "#AFC4FF" : "#2B303B");
        button.Foreground = Paint(nightOn ? "#142449" : "#E1E5EF");
        UpdateIcon();
    }

    void ClearManual()
    {
        manualProfile = queuedProfile = null;
        RenderMode();
    }
}
