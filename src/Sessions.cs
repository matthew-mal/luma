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
        return backgroundBusy || changingScreen || groupTimer.IsEnabled || beforeIdle >= 0 || editing || installing || closing || trial != 0 || busy || brightnessDelta != 0 ||
            pending.Count != 0 || light.IsMouseCaptureWithin;
    }

    async void CheckRules(DateTime now)
    {
        if (Suspended || hold != null || nightOn || observing || ModeBusy() || now < retryRule) return;
        var options = preferences;
        bool rules = options.Automatic && options.Rules.Any(r => !r.Disabled);
        bool advanced=options.Next.Conditions.Count>0;
        if (!rules && !advanced && !options.Tools.Video && activeRule == null) return;
        observing = true;
        try
        {
            AppRule next = null;
            if (rules || advanced || options.Tools.Video)
            {
                bool all = rules && (activeRule != null || options.Rules.Any(r => !r.Disabled && r.Trigger == AppRule.Running));
                var state = await Task.Run(() => AppObservation.Read(all));
                if (Suspended || options != preferences || hold != null || nightOn || ModeBusy()) return;
                if(!state.OwnWindow) lastWindow=state;
                next = Decide(state,now,rules);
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
        try { return File.Exists(ModeFile) && File.ReadLines(ModeFile).Contains(resolution + " " + hz); }
        catch(IOException) { return false; }
        catch(UnauthorizedAccessException) { return false; }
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

    Transition SwitchScreen(Profile next, MonitorTarget device, Profile original, Profile last, string approvals)
    {
        var current = new Profile();
        Rates modes = null;
        using (var panel = new Panel(device))
        {
            current.Brightness = Read(panel, Panel.Brightness);
            if (device.Extended && (next!=null && next.Scene!=null && next.Scene.Contrast>=0 ||
                last!=null && last.HardwareContrast>=0))
                current.HardwareContrast=panel.ControlValue(0x12);
            current.Color = Read(panel, Panel.ColorPreset);
            try { modes = new Rates(panel); current.Hz = modes.Current; }
            catch (Exception) { }
        }
        var baseline = original==null ? current.Copy() : original.Copy();
        if (baseline.HardwareContrast<0) baseline.HardwareContrast=current.HardwareContrast;
        var applied = next == null ? null : next.Copy();
        if (applied != null && !device.Extended)
        {
            applied.Color = 0;
            if (applied.Brightness < 0 && applied.Hz == 0)
                throw new InvalidOperationException("Этот монитор не поддерживает профиль только с цветом.");
        }
        string warning = null;
        if(applied!=null && applied.Hz!=0 && device.Id==lockedScreen) applied.Hz=0;
        if (applied != null && applied.Hz != 0 && applied.Hz != current.Hz &&
            (modes == null || baseline.Hz == 0 || !modes.Options.Contains(applied.Hz) || !File.Exists(approvals) || !File.ReadLines(approvals).Contains(modes.Resolution+" "+applied.Hz)))
        {
            warning = applied.Hz + " Гц пропущено. Сначала подтвердите частоту вручную.";
            if (applied.Color == 0 && applied.Brightness < 0)
                throw new InvalidOperationException(warning);
            applied.Hz = 0;
        }
        if (applied!=null && applied.Scene!=null && device.Extended && applied.Scene.Contrast>=0)
        {
            if (current.HardwareContrast>=0) applied.HardwareContrast=applied.Scene.Contrast;
            else warning="Контраст недоступен.";
        }
        var desired = Combine(baseline, last, applied);
        if (desired.HardwareContrast<0 && last!=null && last.HardwareContrast>=0)
            desired.HardwareContrast=baseline.HardwareContrast;
        bool contrast=desired.HardwareContrast>=0 && desired.HardwareContrast!=current.HardwareContrast;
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
            if (tone || lightChange || contrast)
            {
                using (var panel = new Panel(device))
                {
                    writing = true;
                    if (tone) WriteChecked(panel, Panel.ColorPreset, desired.Color);
                    if (contrast) panel.SetControl(0x12,desired.HardwareContrast);
                    if (lightChange || tone && desired.Brightness >= 0)
                    {
                        if (current.Brightness>=0 && desired.Brightness>=0 && Math.Abs(current.Brightness-desired.Brightness)>6 &&
                            preferences.Next.Conditions.Any(c=>c.Rule.Target==next && (c.Unlocked || c.Dusk)))
                            for (int step=1;step<6;step++)
                                WriteChecked(panel,Panel.Brightness,current.Brightness+(desired.Brightness-current.Brightness)*step/6);
                        desired.Brightness = WriteChecked(panel, Panel.Brightness, desired.Brightness);
                    }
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
                    using (var panel = new Panel(device))
                    {
                        if (tone) panel.Write(Panel.ColorPreset, current.Color);
                        if (lightChange) panel.Write(Panel.Brightness, current.Brightness);
                        if (contrast && current.HardwareContrast>=0) panel.SetControl(0x12,current.HardwareContrast);
                    }
                }
                catch (Exception) { }
            }
            throw;
        }
        if (hz)
        {
            try { using (var panel = new Panel(device)) modes = new Rates(panel); }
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
            if (apply==null) await SwitchPeers(target,change);
            temporary = target == null ? null : change.Baseline;
            activeOverride = change.Applied;
            if (night && !nightOn) beforeNight = activeRule;
            else if (!night) beforeNight = null;
            hold = starting;
            activeRule = rule;
            if (rule != null) {CountSwitch();LogEvent(rule.Target.Name+" · "+Reason());}
            RecordScene(target);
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
            if (!closing && !installing) FadeIn(Get<System.Windows.Controls.Grid>("ActivityBlock"));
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
        RestorePolicy();
        app.Shutdown();
    }

    string Reason()
    {
        if (safeMode) return "Безопасный режим";
        if (Suspended) return "Автоматика на паузе до "+suspendedUntil.ToString("HH:mm");
        if (hold != null) return hold.Label(DateTime.Now);
        var condition=preferences.Next.Conditions.Find(c=>c.Rule==activeRule);
        if (condition!=null) return condition.Summary();
        if (activeRule != null && activeRule == videoRule) return "Кино · на весь экран";
        if (activeRule != null && activeRule.Trigger == AppRule.AnyFull) return "Полноэкранное приложение";
        if (nightOn) return "Ночной режим · вручную";
        if (activeRule != null) return activeRule.App + ".exe · " + AppRule.Labels[activeRule.Trigger];
        if (manualProfile != null) return "Профиль выбран вручную";
        if (AdaptiveOn(DateTime.Now)) return DateTime.Now<learnPause?"Обучение · пауза до "+learnPause.ToString("HH:mm"):"По привычкам";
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
