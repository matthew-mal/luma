using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;
using Forms = System.Windows.Forms;

partial class Luma
{
    MonitorBook monitors = new MonitorBook(null);
    MonitorTarget selectedMonitor;
    bool ExtendedControls { get { return selectedMonitor == null || selectedMonitor.Extended; } }
    bool changingScreen, awaitingLegacy;
    readonly System.Collections.Generic.Dictionary<string,DateTime> pauses =
        new System.Collections.Generic.Dictionary<string,DateTime>();

    string ScreenName
    {
        get { return selectedMonitor == null ? "Выбрать экран" : monitors.Title(selectedMonitor); }
    }

    void LoadMonitorSettings(MonitorTarget[] devices)
    {
        bool existing = File.Exists(configPath);
        try
        {
            XElement root = existing ? Preferences.LoadXml(configPath) : null;
            monitors = new MonitorBook(root);
            preferences = existing ? Preferences.ReadXml(root) : new Preferences();
        }
        catch (Exception)
        {
            monitors = new MonitorBook(null);
            preferences = new Preferences();
            existing = false;
        }
        selectedMonitor = monitors.Resolve(devices);
        awaitingLegacy = existing && selectedMonitor == null && monitors.Id == null;
        if (monitors.Id == null && selectedMonitor != null)
        {
            if (!selectedMonitor.Extended && existing)
            {
                monitors.ReserveLegacy(preferences);
                preferences = monitors.Select(selectedMonitor, preferences);
            }
            else monitors.Bind(selectedMonitor, existing);
            if (existing)
            {
                try { preferences.Save(configPath, monitors); }
                catch (Exception) { LogEvent("Не удалось запомнить привязку монитора"); }
            }
        }
        UpdateMonitorTitle();
    }

    void UpdateMonitorTitle()
    {
        string title = ScreenName;
        win.Title = "Luma · " + title;
        UpdatePercentTitle();
        Get<Expander>("Advanced").IsExpanded = false;
        Get<StackPanel>("DeviceFields").Children.Clear();
        ShowSection("Advanced", ExtendedControls);
        ShowSection("OpenHardware", ExtendedControls);
        Get<Button>("ScreenMenu").ToolTip = title + " · Выбрать монитор";
        Get<TextBlock>("ScreenAbout").Text = title;
        Get<TextBlock>("ScreenReport").Text = selectedMonitor == null ? title :
            selectedMonitor.Name + "  ·  " + selectedMonitor.Model;
        Get<TextBlock>("ScreenNote").Text = ExtendedControls ?
            "Расширенное управление MSI. Настройки и автоматизация относятся к выбранному монитору." :
            "Универсальный режим. Яркость через DDC/CI, частоты через Windows. Цвет и язык меню недоступны.";
        Get<TextBlock>("ColorHint").Visibility = ExtendedControls ? Visibility.Collapsed : Visibility.Visible;
        UpdateIcon();
    }

    string DeviceLabel(MonitorTarget m)
    {
        string title = monitors.Title(m);
        return m.Number + "  ·  " + title + (m.Primary ? "   ·   основной" : "") +
            (m.Mirrored ? "   ·   дублирование" : "");
    }

    void ShowMonitorMenu()
    {
        if (editing || installing || trial != 0 || closing) return;
        if (Get<Border>("MonitorOptions").Visibility == Visibility.Visible) { ClosePicker(); return; }
        ClosePicker();
        RenderScreens(Panel.Devices());
    }

    void RenderScreens(MonitorTarget[] devices)
    {
        var list = Get<StackPanel>("ScreenRows");
        list.Children.Clear();
        foreach (var m in devices)
        {
            bool current = monitors.Id == m.Id;
            var grid = new Grid { Width = CurrentLook.Mode == 1 ? 264 : 280 };
            var number = new Border { CornerRadius = new CornerRadius(6), Background = Paint(current ? "#AFC4FF" : "#454C5D"),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Width = 32, Height = 28,
                Child = new TextBlock { Text = m.Number, HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center, Foreground = Paint(current ? "#142449" : "#F6F7FC"),
                    FontWeight = FontWeights.SemiBold } };
            var label = new StackPanel { Margin = new Thickness(43,0,22,0) };
            label.Children.Add(new TextBlock { Text = monitors.Title(m), TextTrimming = TextTrimming.CharacterEllipsis,
                FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Paint("#F6F7FC") });
            string kind = m.Primary ? "Основной" : "Дополнительный";
            label.Children.Add(new TextBlock { Text = m.Mirrored ? "Режим дублирования" : kind + "  ·  " + m.Model,
                FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Paint("#BBC6DA") });
            grid.Children.Add(number);
            grid.Children.Add(label);
            if (current) grid.Children.Add(new TextBlock { Text = "✓", FontSize = 16, Foreground = Paint("#AFC4FF"),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center });
            var button = new Button { Content = grid, Margin = new Thickness(1,2,1,2), Height = 54,
                IsEnabled = !m.Mirrored, ToolTip = DeviceLabel(m), Background = Paint(current ? "#364662" : "#2B303B") };
            button.Click += delegate { ClosePicker(); SelectMonitor(m); };
            list.Children.Add(button);
        }
        Get<TextBlock>("ScreenHint").Text = devices.Length == 0 ? "Нет доступных экранов. Проверьте подключение." :
            devices.Any(m => m.Mirrored) ? "Для раздельного управления выберите «Расширить» в Windows." :
            "Группы и фоновое расписание доступны в настройках мониторов.";
        ShowSection("MonitorOptions", true);
        Get<ScrollViewer>("MainScroll").ScrollToTop();
        FadeIn(list);
    }

    void SetupScreenTray(Forms.ContextMenuStrip menu)
    {
        var screens = new Forms.ToolStripMenuItem("Мониторы");
        screens.DropDownItems.Add("Обновить список");
        screens.DropDownOpening += delegate
        {
            screens.DropDownItems.Clear();
            foreach (var m in Panel.Devices())
            {
                var item = new Forms.ToolStripMenuItem(DeviceLabel(m).Replace("&","&&")) {
                    Checked = monitors.Id == m.Id, Enabled = !m.Mirrored && !editing && !installing && trial == 0 };
                item.Click += delegate { SelectMonitor(m); };
                screens.DropDownItems.Add(item);
            }
            if (screens.DropDownItems.Count == 0) screens.DropDownItems.Add("Нет доступных экранов").Enabled = false;
        };
        menu.Items.Add(screens);
    }

    void ChangeTarget(MonitorTarget next)
    {
        var book = new MonitorBook(new XElement("luma", monitors.Xml()));
        Preferences options;
        if (awaitingLegacy && next.Extended)
        {
            book.Bind(next, true);
            options = preferences;
        }
        else
        {
            if (awaitingLegacy) book.ReserveLegacy(preferences);
            options = book.Select(next, preferences);
        }
        options.Save(configPath, book);
        awaitingLegacy = false;
        if (monitors.Id != null) pauses[monitors.Id] = pausedUntil;
        selectedMonitor = next;
        SaveSample();
        monitors = book;
        preferences = options;
        activeRule = ignoredRule = beforeNight = null;
        activeOverride = temporary = manualProfile = queuedProfile = null;
        hold = starting = null;
        beforeIdle = -1;
        nightOn = ddc = false;
        modeWarning = null;
        retryDim = retryRule = DateTime.MinValue;
        reconnectAt = DateTime.MaxValue;
        ruleDelay = new RuleDelay();
        events.Clear();
        if (indicator != null) indicator.Hide();
        rates = null;
        Apply(Panel.Brightness, -1);
        Apply(Panel.ColorPreset, -1);
        Apply(Panel.OsdLanguage, -1);
        ShowRates();
        UpdateMonitorTitle();
        RenderPresets();
        RenderPanel();
        ApplyLook();
        if (keys != null) RegisterKeys();
        RestartSchedule();
        DateTime pause;
        if (pauses.TryGetValue(next.Id, out pause) && pause > DateTime.Now)
        {
            pausedUntil = pause;
            timedPause = true;
            ShowScheduleState(DateTime.Now);
        }
        RefreshStudio();
        LogEvent("Выбран монитор " + next.Model);
    }

    async void SelectMonitor(MonitorTarget next)
    {
        if (changingScreen || editing || closing || installing || trial != 0 || next.Mirrored) return;
        changingScreen = true;
        try
        {
            for (int i = 0; i < 40 && (backgroundBusy || busy || pending.Count != 0 || brightnessDelta != 0); i++)
                await Task.Delay(50);
            if (backgroundBusy || busy || editing || closing || installing || trial != 0 || pending.Count != 0 ||
                brightnessDelta != 0 || light.IsMouseCaptureWithin)
            {
                Status("Переключение отложено", "Дождитесь окончания операции и повторите выбор.");
                return;
            }
            groupTimer.Stop();
            groupLevel = -1;
            var devices = Panel.Devices();
            if (!next.On(devices, next.Device)) throw new IOException("Список экранов изменился.");
            if (next.Id != monitors.Id)
            {
                if (devices.Any(x => x.Id == monitors.Id && !x.Mirrored))
                {
                    if (beforeIdle >= 0)
                    {
                        busy = true;
                        try { await RestoreIdle(); } finally { busy = false; }
                    }
                    if (temporary != null && !await SwitchMode(null, null, false)) return;
                }
                if (busy || editing || closing || installing || trial != 0 || pending.Count != 0 || brightnessDelta != 0) return;
                ClosePicker();
                RestorePolicy();
                undoLevel=undoLanguage=confirmedLevel=-1;undoColor=undoHz=0;
                rateCandidate=-1;
                rateMessage="";
                ChangeTarget(next);
            }
            Refresh();
        }
        catch (Exception ex) { Status("Монитор не выбран", ex.Message); }
        finally { changingScreen = false; }
    }
}
