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
        scheduleTimer.Tick += async delegate { await ScheduleTick(DateTime.Now, ReadScheduled, WriteScheduled); };
        On("ScheduleAction", delegate
        {
            if (pausedUntil > DateTime.Now || retryAt > DateTime.Now)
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
        if (!preferences.Plan.Enabled) return;
        DateTime now = DateTime.Now;
        scheduleGeneration++;
        fade = null;
        DateTime until = minutes <= 0 ? preferences.Plan.Next(now) : now.AddMinutes(minutes);
        // Keep an explicit timed hold when the user adjusts brightness again.
        if (minutes >= 0 || pausedUntil <= now || !timedPause)
        {
            pausedUntil = until;
            timedPause = minutes > 0;
        }
        retryAt = DateTime.MinValue;
        ShowScheduleState(now);
    }

    void ShowScheduleState(DateTime now)
    {
        var plan = preferences.Plan;
        var panel = Get<Grid>("ScheduleStatus");
        panel.Visibility = plan.Enabled && preferences.Visible(Preferences.Clock) ? Visibility.Visible : Visibility.Collapsed;
        if (!plan.Enabled) return;
        bool paused = pausedUntil > now, failed = retryAt > now;
        int next = (plan.Index(now) + 1) % plan.Points.Length;
        var label = Get<TextBlock>("ScheduleLabel");
        label.Text = paused ? "Пауза до " + pausedUntil.ToString("HH:mm") :
            failed ? "Нет ответа от монитора" :
            fade != null && lastScheduled != fade.Target ? "Переход к " + fade.Target + "%" :
            "Далее в " + plan.Points[next].Time + "  ·  " + plan.Points[next].Level + "%";
        Get<Button>("ScheduleAction").Content = paused ? "Возобновить" : failed ? "Повторить" : "Пауза  ▾";
    }

    async Task ScheduleTick(DateTime now, Func<Task<int>> read, Func<int, Task<int>> write)
    {
        var plan = preferences.Plan;
        if (!plan.Enabled || installing || trial != 0 || busy || brightnessDelta != 0 ||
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
                int current = await read();
                if (generation != scheduleGeneration) return;
                if (current < 0) throw new InvalidOperationException();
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

    static Task<int> ReadScheduled()
    {
        return Task.Run(() =>
        {
            using (var panel = new Panel()) return Read(panel, Panel.Brightness);
        });
    }

    static Task<int> WriteScheduled(int target)
    {
        return Task.Run(() =>
        {
            using (var panel = new Panel())
            {
                if (!panel.Write(Panel.Brightness, target)) return -1;
                Thread.Sleep(65);
                return Read(panel, Panel.Brightness);
            }
        });
    }
}
