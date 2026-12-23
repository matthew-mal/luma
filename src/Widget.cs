using System;
using System.Reflection;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Markup;

partial class Luma
{
    Window win;
    Slider light;
    readonly Dictionary<byte, int> pending = new Dictionary<byte, int>();
    readonly Dictionary<int, Button> colors = new Dictionary<int, Button>();
    readonly DispatcherTimer timer = new DispatcherTimer
    {
        Interval = TimeSpan.FromMilliseconds(95)
    };
    bool updating, busy, moved;
    bool refreshWhenIdle;
    int color = -1;
    T Get<T>(string name)
        where T : class
    {
        return (T)(win.FindName(name) ?? (settings == null ? null : settings.FindName(name)));
    }

    void On(string name, Action action)
    {
        Get<Button>(name).Click += delegate
        {
            action();
        };
    }

    void Reopen()
    {
        if (editing) { settings.Activate(); return; }
        ShowPanel();
        win.Activate();
        if (installing || trial != 0) return;
        if (busy || pending.Count != 0 || brightnessDelta != 0)
            refreshWhenIdle = true;
        else Refresh();
    }

    void Setup()
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Widget.xaml"))
            win = (Window)XamlReader.Load(stream);
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Settings.xaml"))
            settings = (Window)XamlReader.Load(stream);
        settings.Resources.MergedDictionaries.Add(win.Resources);
        double scale = Math.Min(1, (SystemParameters.WorkArea.Width - 16) / 1040);
        settings.Width = 1040 * scale;
        settings.Height = Math.Min(730 * scale, SystemParameters.WorkArea.Height - 16);
        ((FrameworkElement)settings.Content).LayoutTransform = new ScaleTransform(scale, scale);
        win.SizeChanged += (sender, e) => { Position(); AnimateSize(e.PreviousSize); };
        SetupDisplay();
        win.PreviewKeyDown += (s, e) =>
        {
            if (editing && RecordKey(e)) return;
            if (e.Key != Key.Escape)
                return;
            if (editing)
                CloseSettings();
            else if (trial != 0)
                FinishRate(false);
            else if (picker != Picker.Closed)
                ClosePicker();
            else
                HidePanel();
            e.Handled = true;
        };
        Get<Grid>("Header").MouseLeftButtonDown += DragPanel;
        On("HideBtn", HidePanel);
        On("Refresh", Refresh);
        On("Pin", TogglePin);
        light = Get<Slider>("Light");
        ApplyTheme(preferences.Look);
        light.ValueChanged += delegate
        {
            ShowValue();
            if (!updating)
                Queue(Panel.Brightness, (int)light.Value);
        };
        light.PreviewMouseWheel += AdjustBrightness;
        Get<Grid>("BrightnessRow").PreviewMouseWheel += AdjustBrightness;
        SetupSettings();
        SetupAutomation();
        SetupScheduleEditor();
        SetupProfiles();
        SetupPanelOptions();
        SetupRules();
        SetupTransfer();
        RenderMode();
        Option(4, "Тёплый");
        Option(5, "Норма");
        Option(8, "Холодный");
        Option(11, "Свой");
        timer.Tick += delegate
        {
            timer.Stop();
            Flush();
        };
        SetupPersonalization();
        SetupLayout();
        SetupMotion();
        SetupExtras();
        Enable(false);
    }

    void AdjustBrightness(object sender, MouseWheelEventArgs e)
    {
        if (!light.IsEnabled || e.Delta == 0) return;
        double before = light.Value;
        light.Value += Math.Sign(e.Delta) * preferences.WheelStep;
        if (before != light.Value) showIndicator = true;
        e.Handled = true;
    }

    void ShowValue()
    {
        int value = (int)light.Value;
        Get<TextBlock>("MiniValue").Text = Get<TextBlock>("LightValue").Text = value + "%";
        Get<Slider>("MiniSlider").Value = value;
        int i = 0;
        foreach (Button b in Get<System.Windows.Controls.Primitives.UniformGrid>("Presets").Children)
        {
            bool selected = value == preferences.Levels[i++];
            b.Background = Paint(selected ? "#50402C" : "#2B303B");
            b.Foreground = Paint(selected ? "#FFD58B" : "#E1E5EF");
        }
    }

    void Option(int v, string title)
    {
        var b = new Button
        {
            Content = title,
            FontSize = 13
        };
        if (v == 11)
            b.ToolTip = "Пользовательский режим из меню монитора";
        colors.Add(v, b);
        Get<System.Windows.Controls.Primitives.UniformGrid>("Colors").Children.Add(b);
        b.Click += delegate
        {
            if (v != color || busy || pending.ContainsKey(Panel.ColorPreset))
                Queue(Panel.ColorPreset, v);
        };
    }

    void Enable(bool ok)
    {
        Get<UIElement>("Controls").IsEnabled = ok;
        Get<UIElement>("Refresh").IsEnabled = ok;
    }

    void Status(string message, string error = null)
    {
        if (error != null) LogEvent("Ошибка · " + message);
        Get<TextBlock>("State").Text = message;
        Get<System.Windows.Shapes.Ellipse>("Dot").Fill = Paint(error != null ? "#FFAF70" : busy ? "#FFCB6D" : "#72DBB8");
        var e = Get<TextBlock>("Error");
        e.Text = error ?? "";
        e.Visibility = error == null ? Visibility.Collapsed : Visibility.Visible;
    }

    string Connected()
    {
        if (color < 0)
            return "Монитор не сообщил цветовую температуру";
        return colors.ContainsKey(color) ? "Режим «" + colors[color].Content + "»" : "Режим монитора 0x" + (color - 256).ToString("X2");
    }

    static int Read(Panel m, byte id)
    {
        int max;
        int v = m.Read(id, out max);
        if (v < 0)
        {
            Thread.Sleep(60);
            v = m.Read(id, out max);
        }

        if (id == Panel.Brightness && (max != 100 || v > max))
            return -1;
        return id == Panel.ColorPreset ? Panel.ColorCommand(v) : v;
    }

    void Apply(byte id, int v)
    {
        updating = true;
        if (id == Panel.OsdLanguage)
        {
            language = v;
            Get<Button>("Language").Content = (Panel.Languages.ContainsKey(v) ? Panel.Languages[v] : v < 0 ? "Недоступно" : "Код " + v.ToString("X2")) + "   ▾";
            Get<Button>("Language").IsEnabled = v >= 0;
        }
        else if (id == Panel.ColorPreset)
        {
            color = v;
            foreach (var p in colors)
            {
                p.Value.IsEnabled = v >= 0;
                p.Value.Background = Paint(v == p.Key ? "#AFC4FF" : "#2B303B");
                p.Value.Foreground = Paint(v == p.Key ? "#142449" : "#E1E5EF");
                p.Value.FontWeight = v == p.Key ? FontWeights.SemiBold : FontWeights.Normal;
            }
        }
        else
        {
            Get<Slider>("MiniSlider").IsEnabled = light.IsEnabled = v >= 0;
            if (v >= 0)
            {
                light.Value = v;
                ShowValue();
            }
            else
                Get<TextBlock>("MiniValue").Text = Get<TextBlock>("LightValue").Text = "—";
            Get<UIElement>("Presets").IsEnabled = v >= 0;
        }

        updating = false;
        UpdateCompact();
        UpdateIcon();
    }

    async void Refresh()
    {
        if (busy || pending.Count > 0 || trial != 0 || installing || closing)
            return;
        ClosePicker();
        refreshWhenIdle = false;
        busy = true;
        Enable(false);
        Status("Чтение настроек…");
        try
        {
            var values = await Task.Run(() => Snapshot());
            ShowRates();
            foreach (var p in values)
                Apply(p.Key, p.Value);
            busy = false;
            Enable(true);
            ddc = values[Panel.Brightness] >= 0 || color >= 0 || language >= 0;
            LogEvent(ddc ? "Параметры монитора прочитаны" : "Нет ответа DDC/CI");
            if (values[Panel.Brightness] < 0) ScheduleReconnect();
            else ConnectionReady();
            if (editing && draft != null) ProfileOptions();
            Status(Connected(), values[Panel.Brightness] < 0 ? "Яркость недоступна. Проверьте HDR и подключение." : modeWarning);
        }
        catch (Exception e)
        {
            busy = false;
            Enable(false);
            Get<Button>("Refresh").IsEnabled = true;
            rates = null;
            ShowRates();
            ScheduleReconnect();
            ddc = false;
            Status("Нет связи", e.Message);
        }
        refreshWhenIdle = false;
        if (editing && activeTab == "Health") ShowReport();
    }

    Dictionary<byte, int> Snapshot()
    {
        using (var m = new Panel())
        {
            try
            {
                rates = new Rates(m.DisplayName);
            }
            catch
            {
                rates = null;
            }

            return new byte[]
            {
                Panel.Brightness,
                Panel.ColorPreset,
                Panel.OsdLanguage
            }.ToDictionary(id => id, id => Read(m, id));
        }
    }

    // Coalesce slider movement while one DDC/CI command is in flight.
    void Queue(byte id, int v)
    {
        if (id == Panel.Brightness || id == Panel.ColorPreset) ClearManual();
        if (id == Panel.Brightness)
        {
            if (beforeIdle >= 0) CancelIdle();
            PauseSchedule();
            brightnessDelta = 0;
        }
        pending[id] = v;
        Get<Button>("Hz").IsEnabled = false;
        if (!timer.IsEnabled)
            timer.Start();
    }

    async void Flush()
    {
        if (busy) { if (brightnessDelta != 0 || pending.Count != 0) timer.Start(); return; }
        if (pending.Count == 0 && brightnessDelta == 0) { showIndicator = false; return; }
        busy = true;
        Status("Применение…");
        string error = null;
        while (pending.Count > 0 || brightnessDelta != 0)
        {
            if (pending.Count == 0)
            {
                try { await ResolveBrightness(); }
                catch (Exception e) { error = e.Message; }
                continue;
            }
            var p = pending.First();
            pending.Remove(p.Key);
            try
            {
                var result = await Task.Run(() =>
                {
                    using (var m = new Panel())
                    {
                        return WriteChecked(m, p.Key, p.Value);
                    }
                });
                if (!pending.ContainsKey(p.Key))
                {
                    Apply(p.Key, result);
                    if (p.Key == Panel.ColorPreset && result == p.Value && queuedProfile == null)
                        NotifyDetail("Цветовая температура", colors.ContainsKey(result) ? colors[result].Content.ToString() : Connected());
                    else LogEvent(p.Key == Panel.Brightness ? "Яркость · " + result + "%" : "Изменение параметра монитора");
                    if (result != p.Value)
                        error = p.Key == Panel.OsdLanguage ? "Монитор не подтвердил выбранный язык." : "Монитор не подтвердил значение. Проверьте HDR и режим изображения.";
                }
            }
            catch (Exception e)
            {
                error = e.Message;
            }
        }

        busy = false;
        ShowRates();
        if (error != null)
        {
            refreshWhenIdle = false;
            ScheduleReconnect();
        }
        if (queuedProfile != null)
        {
            if (error == null) ConfirmManual(queuedProfile);
            queuedProfile = null;
        }
        if (showIndicator && error == null && Get<TextBlock>("LightValue").Text.EndsWith("%"))
            ShowIndicator((int)light.Value, preferences.Position);
        showIndicator = false;
        if (error != null && !win.IsVisible && tray != null && !Quiet)
            tray.ShowBalloonTip(3000, "Luma", error, System.Windows.Forms.ToolTipIcon.Warning);
        Status(error == null ? Connected() : "Проверьте монитор", error);
        if (refreshWhenIdle && win.IsVisible) Refresh();
    }
}
