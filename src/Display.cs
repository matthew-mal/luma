using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

partial class Luma
{
    Rates rates;
    enum Picker
    {
        Closed,
        Frequency,
        Language,
        Pause
    }

    Picker picker;
    int language = -1, trial;
    const int ConfirmSeconds = 15;
    bool wasTop;
    readonly DispatcherTimer countdown = new DispatcherTimer
    {
        Interval = TimeSpan.FromMilliseconds(200)
    };
    readonly System.Diagnostics.Stopwatch elapsed = new System.Diagnostics.Stopwatch();
    void SetupDisplay()
    {
        On("Hz", () => TogglePicker(Picker.Frequency));
        On("Language", () => TogglePicker(Picker.Language));
        On("Keep", () => FinishRate(true));
        On("Undo", () => FinishRate(false));
        countdown.Tick += delegate
        {
            TickRate();
        };
        win.IsVisibleChanged += delegate
        {
            if (!win.IsVisible)
            {
                ClosePicker();
                if (trial != 0)
                    FinishRate(false);
            }
        };
    }

    void ShowRates()
    {
        var b = Get<Button>("Hz");
        b.IsEnabled = rates != null && rates.Options.Count > 1;
        Get<Button>("DockRate").Content=rates==null?"—":rates.Current+" Гц";
        Get<Button>("DockRate").IsEnabled=b.IsEnabled;
        b.Content = rates == null ? "Недоступно" : rates.Current + " Гц   ▾";
        UpdateCompact();
        UpdateIcon();
        b.ToolTip = rates == null ? "Обновите список режимов" : rates.Resolution + "  ·  Частоты Windows";
    }

    void ClosePicker()
    {
        ShowSection("MonitorOptions", false);
        picker = Picker.Closed;
        Get<ScrollViewer>("Picker").Visibility = Visibility.Collapsed;
    }

    void TogglePicker(Picker kind)
    {
        if (picker == kind)
        {
            ClosePicker();
            return;
        }

        if (kind == Picker.Frequency && (busy || pending.Count > 0 || rates == null))
            return;
        ShowSection("MonitorOptions", false);
        picker = kind;
        var grid = Get<UniformGrid>("Choices");
        var scroll = Get<ScrollViewer>("Picker");
        grid.Children.Clear();
        grid.Columns = kind == Picker.Frequency ? 3 : 2;
        if (kind == Picker.Pause)
        {
            foreach (int duration in new[] { 30, 60, 120, 0, -2 })
                AddChoice(grid, duration == -2 ? "До завтра" : duration == 0 ? "До след. точки" : duration + " мин", false, () => PauseSchedule(duration));
        }
        else if (kind == Picker.Frequency)
        {
            foreach (int hz in rates.Options.Reverse())
                AddChoice(grid, hz + " Гц", hz == rates.Current, () => BeginRate(hz));
        }
        else
        {
            foreach (var pair in Panel.Languages)
                AddChoice(grid, pair.Value, pair.Key == language, () =>
                {
                    if (language != pair.Key || busy || pending.ContainsKey(Panel.OsdLanguage))
                        Queue(Panel.OsdLanguage, pair.Key);
                });
        }

        scroll.MaxHeight = Math.Max(75, Math.Min(205, SystemParameters.WorkArea.Height - 450));
        scroll.Visibility = Visibility.Visible;
        scroll.ScrollToTop();
    }

    void AddChoice(UniformGrid grid, string title, bool selected, Action select)
    {
        var b = new Button
        {
            Content = title,
            FontSize = 13,
            Height = 31,
            Margin = new Thickness(3)
        };
        if (selected)
        {
            b.Background = Paint("#AFC4FF");
            b.Foreground = Paint("#142449");
        }

        b.Click += delegate
        {
            ClosePicker();
            select();
        };
        grid.Children.Add(b);
    }

    Profile afterRate;

    void BeginRate(int hz, Profile profile = null)
    {
        if (rates == null || hz == rates.Current || trial != 0 || busy || pending.Count > 0 || brightnessDelta != 0)
            return;
        try
        {
            rates.TryRate(hz);
            trial = hz;
            if(CurrentLook.Mode==3)RenderDock(true);
            afterRate = profile;
            wasTop = win.Topmost;
            win.Topmost = true;
            Enable(false);
            Get<Button>("Pin").IsEnabled = false;
            Get<UIElement>("Controls").Visibility = Visibility.Collapsed;
            Get<UIElement>("Confirm").Visibility = Visibility.Visible;
            Get<TextBlock>("Question").Text = "Оставить " + hz + " Гц?";
            Status(rates.Resolution + "  ·  " + hz + " Гц");
            elapsed.Restart();
            countdown.Start();
            TickRate();
            win.Activate();
            Get<Button>("Undo").Focus();
        }
        catch (Exception e)
        {
            if (trial != 0)
                FinishRate(false);
            Status("Частота не применена", e.Message);
        }
    }

    void TickRate()
    {
        int left = ConfirmSeconds - (int)elapsed.Elapsed.TotalSeconds;
        if (left <= 0)
        {
            FinishRate(false);
            return;
        }

        Get<TextBlock>("Countdown").Text = "Возврат к " + rates.Current + " Гц через " + left + " с";
    }

    bool Restore()
    {
        try
        {
            return rates.Restore();
        }
        catch
        {
            return false;
        }
    }

    void CancelOnExit()
    {
        countdown.Stop();
        if (trial != 0)
        {
            Restore();
            trial = 0;
        }
    }

    void FinishRate(bool keep)
    {
        if (trial == 0)
            return;
        int target = trial;
        Profile profile = afterRate;
        afterRate = null;
        trial = 0;
        countdown.Stop();
        elapsed.Stop();
        bool saved = false;
        if (keep && elapsed.Elapsed.TotalSeconds < ConfirmSeconds)
        {
            try
            {
                saved = rates.Keep(target);
            }
            catch
            {
                saved = false;
            }
        }

        if (saved)
        {
            undoLevel=undoLanguage=-1;undoColor=0;undoHz=rates.Current;
            lockedScreen=null;
            rateBase=null;rateCandidate=-1;rateAfter=DateTime.Now.AddSeconds(preferences.Smart.Min);
            RememberMode(rates.Resolution, target);
            if (profile == null) NotifyDetail("Частота обновления", target + " Гц");
            if (temporary != null && activeOverride != null)
            {
                temporary.Hz = target;
                activeOverride.Hz = 0;
            }
            if (profile == null) ClearManual();
        }
        bool ok = saved || Restore();
        win.Topmost = wasTop;
        Get<UIElement>("Confirm").Visibility = Visibility.Collapsed;
        Get<UIElement>("Controls").Visibility = Visibility.Visible;
        Get<Button>("Pin").IsEnabled = true;
        Enable(true);
        if (!ok || keep && !saved)
        {
            Status("Проверьте частоту", ok ? "Windows не сохранила частоту. Возвращён прежний режим." : "Проверьте частоту в параметрах дисплея Windows и нажмите ↻.");
            return;
        }

        if (saved && profile != null)
        {
            QueueProfile(profile);
            if (pending.Count != 0) { refreshWhenIdle = true; return; }
        }
        if (win.IsVisible)
            Refresh();
        else
            Status(Connected());
    }
}
