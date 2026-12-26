using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

partial class Luma
{
    readonly string configPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Luma", "settings.xml");
    readonly string startupFolder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
    readonly string exePath = Assembly.GetExecutingAssembly().Location;
    readonly string[] presetNames = { "Ночь", "Обычно", "День" };
    readonly Slider[] levelEditors = new Slider[3];
    Preferences preferences = new Preferences();
    Hotkeys keys;
    string keyConflict;
    bool editing, startupEnabled;
    int brighter, dimmer;
    string capture;
    readonly System.Diagnostics.Stopwatch hiddenByFocus = new System.Diagnostics.Stopwatch();

    void InitializeSettings()
    {
        BackupLegacy();
        LoadMonitorSettings(Panel.Devices());
        RenderPresets();
        RenderPanel();
        ApplyLook();
        keys = new Hotkeys(win, HotkeyPressed, ApplyProfile, () => OpenRing(false), Emergency, OpenCommands);
        RegisterKeys();
    }

    void RegisterKeys()
    {
        keyConflict = keys.Apply(preferences);
        if (keyConflict != null && tray != null && !Quiet)
            tray.ShowBalloonTip(4000, "Luma · Горячие клавиши", keyConflict + " занято. Выберите другое сочетание в настройках.", System.Windows.Forms.ToolTipIcon.Info);
    }

    void SetupSettings()
    {
        On("Settings", ToggleSettings);
        On("CancelSettings", CloseSettings);
        On("SaveSettings", SaveSettings);
        On("Defaults", delegate
        {
            if (Get<StackPanel>("ScheduleOptions").Visibility == Visibility.Visible)
            {
                LoadScheduleEditor(new Schedule());
                Notice(null);
            }
            else ResetPage();
        });
        On("Brighter", () => Capture("Brighter"));
        On("Dimmer", () => Capture("Dimmer"));
        Get<CheckBox>("UseKeys").Checked += delegate { ShowKeyOptions(true); };
        Get<CheckBox>("UseKeys").Unchecked += delegate { ShowKeyOptions(false); };
        string[] buttonNames = { "Night", "Usual", "Day" };
        for (int i = 0; i < presetNames.Length; i++)
        {
            int index = i;
            var row = new Grid { Height = 32 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(75) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(51) });
            var label = new TextBlock { Text = presetNames[i], VerticalAlignment = VerticalAlignment.Center };
            var slider = new Slider { Maximum = 100, Foreground = Paint("#FFCB6D") };
            System.Windows.Automation.AutomationProperties.SetName(slider, label.Text);
            var number = new TextBlock { HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center, Foreground = slider.Foreground, Text = "0%" };
            slider.ValueChanged += delegate { number.Text = (int)slider.Value + "%"; };
            Grid.SetColumn(slider, 1);
            Grid.SetColumn(number, 2);
            row.Children.Add(label);
            row.Children.Add(slider);
            row.Children.Add(number);
            Get<StackPanel>("Levels").Children.Add(row);
            levelEditors[i] = slider;
            On(buttonNames[i], delegate
            {
                PauseSchedule();
                MoveToPreset(preferences.Levels[index]);
            });
        }
        RenderPresets();
        win.Deactivated += delegate
        {
            if (!ShouldAutoHide() || !win.IsVisible) return;
            DelayHide();
        };
    }

    bool ShouldAutoHide()
    {
        return preferences.Look.Mode!=3 && preferences.AutoHide && !win.Topmost && !editing && trial == 0 && !installing;
    }

    void ToggleTray()
    {
        // Clicking the tray icon also deactivates the panel before the click arrives.
        if (editing) { settings.Activate(); return; }
        if (win.IsVisible) HidePanel();
        else if (!hiddenByFocus.IsRunning || hiddenByFocus.ElapsedMilliseconds > System.Windows.Forms.SystemInformation.DoubleClickTime + 250) Reopen();
        hiddenByFocus.Reset();
    }

    void RenderPresets()
    {
        int i = 0;
        foreach (Button button in Get<System.Windows.Controls.Primitives.UniformGrid>("Presets").Children)
        {
            button.Content = preferences.Smart.Presets[i] + "  " + preferences.Levels[i] + "%";
            i++;
        }
        if (Get<TextBlock>("LightValue").Text.EndsWith("%")) ShowValue();
    }

    void Notice(string text)
    {
        var notice = Get<TextBlock>("SettingsNotice");
        notice.Text = text ?? "";
        notice.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
    }

    void ShowKeyOptions(bool enabled)
    {
        Get<StackPanel>("KeyOptions").Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        Capture(null);
    }

    void Capture(string name)
    {
        capture = name;
        if (ringChord != 0) Get<Button>("RingKey").Content = name == "RingKey" ? "Нажмите клавиши…" : Hotkeys.Describe(ringChord);
        Get<Button>("Brighter").Content = name == "Brighter" ? "Нажмите клавиши…" : Hotkeys.Describe(brighter);
        Get<Button>("Dimmer").Content = name == "Dimmer" ? "Нажмите клавиши…" : Hotkeys.Describe(dimmer);
        if (draft != null)
            Get<Button>("ProfileKey").Content = name == "ProfileKey" ? "Нажмите клавиши…" :
                draft.Key == 0 ? "Назначить клавиши" : Hotkeys.Describe(draft.Key);
        Notice(name == null ? null : "Нажмите Ctrl или Alt вместе с клавишей. Esc отменяет ввод.");
    }

    bool RecordKey(KeyEventArgs e)
    {
        if (capture == null) return false;
        e.Handled = true;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape) { Capture(null); return true; }
        if (key == Key.LeftAlt || key == Key.RightAlt || key == Key.LeftCtrl || key == Key.RightCtrl ||
            key == Key.LeftShift || key == Key.RightShift) return true;
        int value = Hotkeys.Chord((int)Keyboard.Modifiers, KeyInterop.VirtualKeyFromKey(key));
        if (!Hotkeys.Valid(value))
        {
            Notice("Используйте Ctrl или Alt с буквой, цифрой, стрелкой, PgUp, PgDn или F1–F11.");
            return true;
        }
        if (value == Hotkeys.Rescue) { Notice("Сочетание зарезервировано для отключения затемнения."); return true; }
        if (capture == "RingKey") ringChord = value;
        else if (capture == "Brighter") brighter = value;
        else if (capture == "ProfileKey" && draft != null) draft.Key = value;
        else dimmer = value;
        Capture(null);
        return true;
    }

    void ShowGeneral(Preferences options)
    {
        brighter = options.Brighter;
        dimmer = options.Dimmer;
        Get<CheckBox>("AutoHide").IsChecked = options.AutoHide;
        Get<CheckBox>("UseKeys").IsChecked = options.KeysEnabled;
        ShowKeyOptions(options.KeysEnabled);
        Get<Slider>("Step").Value = options.Step;
        for (int i = 0; i < 3; i++) levelEditors[i].Value = options.Levels[i];
    }

    void ToggleSettings()
    {
        if (editing) { CloseSettings(); return; }
        if (installing || trial != 0 || changingMode || closing) return;
        editing = true;
        StartEditor();
        Get<ScrollViewer>("PreferencesPage").ScrollToTop();
        ClosePicker();
        if (keys != null) keys.Clear();
        LoadEditors(preferences);
        ShowBackups();
        SelectTab(false);
        var startup = Get<CheckBox>("StartAtLogin");
        startup.IsEnabled = true;
        if (keyConflict != null) Notice("Сочетание " + keyConflict + " занято. Выберите другое.");
        try
        {
            startupEnabled = Shortcuts.StartupEnabled(startupFolder, exePath);
            startup.IsChecked = startupEnabled;
        }
        catch (Exception e)
        {
            startup.IsEnabled = false;
            startup.IsChecked = false;
            Notice(e.Message);
        }
    }

    void CloseSettings()
    {
        if (labWriting) { Notice("Дождитесь ответа монитора.");return; }
        EndLab();
        CloseRing();
        if (breakPreview) CloseBreak();
        if (indicator != null && indicator.IsHitTestVisible) { fadeOut.Stop(); indicator.Hide(); }
        editing = false;
        capture = null;
        FinishEditor();
        if (keys != null) RegisterKeys();
    }

    Preferences ReadEditors()
    {
        var options = new Preferences {
            Brighter = brighter, Dimmer = dimmer,
            KeysEnabled = Get<CheckBox>("UseKeys").IsChecked == true,
            Step = (int)Get<Slider>("Step").Value,
            AutoHide = Get<CheckBox>("AutoHide").IsChecked == true
        };
        for (int i = 0; i < 3; i++) options.Levels[i] = (int)levelEditors[i].Value;
        return options;
    }

    void SaveSettings()
    {
        Capture(null);
        if (labWriting || busy && activeTab=="Tint") { Notice("Дождитесь ответа монитора.");return; }
        var options = ReadEditors();
        try { options.Plan = ReadScheduleEditor(); }
        catch (ArgumentException e)
        {
            SelectTab(true);
            Notice(e.Message);
            Get<ScrollViewer>("PreferencesPage").ScrollToBottom();
            return;
        }
        if (options.Brighter == options.Dimmer && !options.KeysEnabled)
        {
            options.Brighter = preferences.Brighter;
            options.Dimmer = preferences.Dimmer;
        }
        if (options.Brighter == options.Dimmer)
        {
            OpenTab("Keys");
            Notice("Для двух действий нужны разные сочетания.");
            return;
        }
        ReadPanelOptions(options);
        if (!SaveLook(options)) return;
        if (!ReadIdle(options.Extra)) return;
        ReadExtras(options.Extra);
        if (!ReadProfiles(options) || !ReadRules(options) || !ReadStudio(options) || !ReadNext(options) || !ReadSmart(options)) return;
        if (keys != null)
        {
            string conflict = keys.Apply(options);
            if (conflict != null) { OpenTab(options.Profiles.Exists(p => p.Key != 0 && Hotkeys.Describe(p.Key) == conflict) ? "Profile" : "Keys"); Notice("Сочетание " + conflict + " занято. Выберите другое."); return; }
            keys.Clear();
        }
        var startup = Get<CheckBox>("StartAtLogin");
        bool change = startup.IsEnabled && startup.IsChecked != startupEnabled;
        bool saved = false;
        var updatedBook = new MonitorBook(new System.Xml.Linq.XElement("luma", monitors.Xml()));
        updatedBook.Rename(Get<TextBox>("ScreenAlias").Text);
        try
        {
            if (File.Exists(configPath)) Backup("previous");
            options.Save(configPath, updatedBook);
            saved = true;
            if (change) Shortcuts.Shortcut(startupFolder, exePath, !startupEnabled, true);
        }
        catch (Exception e)
        {
            if (saved)
            {
                try { preferences.Save(configPath, monitors); } catch (Exception) { }
            }
            Notice("Не удалось сохранить настройки. " + e.Message);
            return;
        }
        bool planChanged = !preferences.Plan.SameAs(options.Plan);
        bool shadeChanged = preferences.Tools.Dark != options.Tools.Dark || preferences.Tools.Clock != options.Tools.Clock ||
            preferences.Tools.Night != options.Tools.Night || preferences.Tools.Shade != options.Tools.Shade;
        monitors = updatedBook;
        if (options.Smart.Beta!=preferences.Smart.Beta)
        {
            available=null;
            if(updateButton!=null) RenderUpdates(null);
        }
        preferences = options;
        UpdateMonitorTitle();
        ScheduleChecks(true);
        if (manualProfile != null)
            manualProfile = options.Profiles.Find(p => p.Name == manualProfile.Name && p.Color == manualProfile.Color &&
                p.Hz == manualProfile.Hz && p.Brightness == manualProfile.Brightness);
        ruleDelay = new RuleDelay();
        if (planChanged) RestartSchedule();
        RenderPresets();
        RenderPanel();
        CloseSettings();
        if (shadeChanged) shadeSuspended = false;
        RefreshStudio();
        if (nightOn) ChangeTemporary(null, true);
    }
}
