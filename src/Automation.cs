using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

partial class Luma
{
    readonly DispatcherTimer scheduleTimer = new DispatcherTimer();
    BrightnessFade fade;
    int lastScheduled = -1;
    DateTime activeStart, pausedUntil, retryAt, lastTick;
    int scheduleGeneration;
    bool timedPause;

    void SetupAutomation()
    {
        setScheduledColor = SetScheduledColor;
        scheduleTimer.Tick += async delegate { await ScheduleTick(DateTime.Now, ReadScheduled, WriteScheduled); };
        On("ScheduleAction", delegate
        {
            if (activeRule != null || hold != null) DismissRule();
            else if (nightOn) ChangeTemporary(null, false);
            else if (pausedUntil > DateTime.Now || retryAt > DateTime.Now)
                RestartSchedule();
            else TogglePicker(Picker.Pause);
        });
    }

    void RestartSchedule()
    {
        scheduleTimer.Stop();
        scheduleGeneration++;
        pausedUntil = retryAt = lastTick = DateTime.MinValue;
        fade = null;
        ShowScheduleState(DateTime.Now);
        if (!preferences.Plan.Enabled) return;
        scheduleTimer.Interval = TimeSpan.FromMilliseconds(500);
        scheduleTimer.Start();
    }

    void PauseSchedule(int minutes = -1)
    {
        if (!preferences.Plan.Enabled || temporary != null) return;
        DateTime now = DateTime.Now;
        scheduleGeneration++;
        fade = null;
        DateTime until = minutes == -2 ? now.Date.AddDays(1) : minutes <= 0 ? preferences.Plan.Next(now) : now.AddMinutes(minutes);
        // Keep an explicit timed hold when the user adjusts brightness again.
        if (minutes != -1 || pausedUntil <= now || !timedPause)
        {
            pausedUntil = until;
            timedPause = minutes != -1 && minutes != 0;
        }
        retryAt = DateTime.MinValue;
        ShowScheduleState(now);
    }

    void ShowScheduleState(DateTime now)
    {
        var plan = preferences.Plan;
        RenderMode();
        var panel = Get<Grid>("ScheduleStatus");
        bool details = editing ? Get<CheckBox>("SmartStatus").IsChecked == true : preferences.Extra.Status;
        panel.Visibility = CurrentLook.Mode == 0 && (CurrentHidden & Preferences.Clock) == 0 &&
            (temporary != null || plan.Enabled || beforeIdle >= 0) ? Visibility.Visible : Visibility.Collapsed;
        bool paused = pausedUntil > now, failed = retryAt > now;
        var label = Get<TextBlock>("ScheduleLabel");
        var info = Get<TextBlock>("NextInfo");
        string more = "";
        bool changing = fade != null && lastScheduled != fade.Target;
        if (plan.Enabled && !failed && !paused && temporary == null && beforeIdle < 0)
        {
            var when = plan.Next(now);
            var next = plan.Current(when);
            more = (when.Date > now.Date ? "Завтра " : "Далее ") + next.Time + "  →  " + next.Level + "%";
            int duration = (int)(plan.End(when) - when).TotalMinutes;
            if (duration > 0) more += " за " + duration + " мин";
            if (plan.Location != null) more += "\n" + plan.Location.Summary(now);
        }
        label.Text = beforeIdle >= 0 ? "Затемнение при простое" :
            hold != null ? (hold.Until==DateTime.MaxValue ? "Сцена · " : "Таймер · ") + activeOverride.Name :
            nightOn ? "Ночной режим" :
            activeRule != null ? "Автопрофиль · " + activeRule.Target.Name :
            paused ? "Пауза до " + pausedUntil.ToString("HH:mm") :
            failed ? "Нет ответа от монитора" :
            !plan.Enabled ? "Расписание выключено" :
            changing ? "Переход к " + fade.Target + "%" :
            details ? "Расписание активно" : more.Split('\n')[0];
        if (hold != null) more = hold.Label(now);
        else if (activeRule != null) more = Reason();
        info.Text = more;
        info.ToolTip = more;
        label.ToolTip = label.Text;
        info.Visibility = details && more != "" ? Visibility.Visible : Visibility.Collapsed;
        ShowSection("ScheduleAction", beforeIdle < 0 && (temporary != null || plan.Enabled));
        Get<Button>("ScheduleAction").Content = temporary != null ? "Вернуть" : paused ? "Возобновить" : failed ? "Повторить" : "Пауза  ▾";
    }

    async Task ScheduleTick(DateTime now, Func<Task<int>> read, Func<int, Task<int>> write)
    {
        var plan = preferences.Plan;
        if (Suspended || !plan.Enabled || beforeIdle >= 0 || closing || temporary != null || installing || trial != 0 || busy || brightnessDelta != 0 ||
            pending.Count != 0 || light.IsMouseCaptureWithin) return;
        if (now < pausedUntil || now < retryAt) return;
        pausedUntil = retryAt = DateTime.MinValue;

        if (lastTick > now || (now - lastTick).TotalSeconds > 45 || plan.Start(now) != activeStart)
            fade = null;
        lastTick = now;
        int target = fade == null ? -1 : fade.Value(now);
        bool changing = fade == null || lastScheduled != fade.Target;
        var interval = TimeSpan.FromMilliseconds(changing ? 500 : 3000);
        if (scheduleTimer.Interval != interval) scheduleTimer.Interval = interval;
        if (fade != null && lastScheduled == target) return;

        int generation = scheduleGeneration;
        busy = true;
        try
        {
            if (fade == null)
            {
                int mode = plan.Current(now).Color;
                if (mode != 0 && ExtendedControls)
                {
                    int resultColor = await setScheduledColor(mode);
                    if (generation != scheduleGeneration) return;
                    if (resultColor != mode) throw new InvalidOperationException();
                    Apply(Panel.ColorPreset, mode);
                }
                int current = await read();
                if (generation != scheduleGeneration) return;
                if (current < 0) throw new InvalidOperationException();
                if (activeStart != plan.Start(now)) ClearManual();
                activeStart = plan.Start(now);
                fade = new BrightnessFade(plan, now, current);
                lastScheduled = current;
                target = fade.Value(now);
                if (target == current)
                {
                    Apply(Panel.Brightness, current);
                    return;
                }
            }
            int result = await write(target);
            if (generation != scheduleGeneration) return;
            if (result != target) throw new InvalidOperationException();
            lastScheduled = result;
            Apply(Panel.Brightness, result);
        }
        catch (Exception)
        {
            if (generation == scheduleGeneration)
            {
                fade = null;
                retryAt = now.AddMinutes(1);
                ScheduleReconnect();
            }
        }
        finally
        {
            busy = false;
            ShowScheduleState(now);
            if (refreshWhenIdle && win.IsVisible) Refresh();
        }
    }

    Func<int, Task<int>> setScheduledColor;
    Task<int> SetScheduledColor(int mode)
    {
        return Task.Run(() =>
        {
            using (var panel = new Panel(selectedMonitor))
            {
                if (Read(panel, Panel.ColorPreset) == mode) return mode;
                return WriteChecked(panel, Panel.ColorPreset, mode);
            }
        });
    }

    Task<int> ReadScheduled()
    {
        return Task.Run(() =>
        {
            using (var panel = new Panel(selectedMonitor)) return Read(panel, Panel.Brightness);
        });
    }

    Task<int> WriteScheduled(int target)
    {
        return Task.Run(() =>
        {
            using (var panel = new Panel(selectedMonitor))
            {
                if (!panel.Write(Panel.Brightness, target)) return -1;
                Thread.Sleep(65);
                int result = Read(panel, Panel.Brightness);
                return result >= 0 && result == panel.Expected(Panel.Brightness, target) ? target : -1;
            }
        });
    }
}
