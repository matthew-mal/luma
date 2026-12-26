using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Forms = System.Windows.Forms;

partial class Luma
{
    Window settings;
    Appearance lookDraft;
    bool filling, returnToPanel;
    Appearance CurrentLook { get { return editing && lookDraft != null ? lookDraft : preferences.Look; } }
    int CurrentHidden
    {
        get { return editing && lookDraft != null ? sections.Where(s => s.Value.IsChecked != true).Sum(s => s.Key) : preferences.Hidden; }
    }

    static readonly string[] pages = { "General", "Look", "Panel", "Tray", "Keys", "Profile", "Rule", "Schedule", "Idle", "Alerts", "Center", "AutoHz", "Clockwork", "Tint", "Dock", "Adapt", "Builder", "Lab", "Mobile", "System", "Group", "Shade", "Radial", "Video", "Break", "Stats", "Health", "Versions", "Files", "About" };
    static readonly string[] pageLabels = { "Основные", "Оформление", "Панель", "Трей и мышь", "Горячие клавиши", "Профили и сцены", "Автоматизация", "Расписание", "Бездействие", "Уведомления", "Центр управления", "Авточастота", "Таймеры", "Температура", "Floating Dock", "Адаптация", "Условия", "Изображение", "Телефон", "Состояние", "Мониторы", "Затемнение", "Круговое меню", "Кино", "Перерывы", "Статистика", "Диагностика", "Обновления", "Копии и импорт", "О программе" };
    static readonly string[] keywords = {
        "автозагрузка запуск положение курсор края закрепить поверх скрывать задержка пресеты яркости",
        "темы цвет прозрачность стекло acrylic тень анимации акцент ползунок hex палитра светлая тёмная oled",
        "компактный режим размер минимальный порядок скрыть язык частота герцовка",
        "мышь колесико колёсико клик действия значок иконка процент",
        "быстрые команды клавиатура сочетание шаг ярче темнее", "сцены игры монитор герцовка цвет температура",
        "приложения ночной режим правила exe задержка игры полный экран исключения", "график автояркость дни неделя будни переход температура восход закат город солнце", "простой затемнение игры видео исключения",
        "индикатор osd положение уведомления размер", "приоритет пауза история симуляция", "герцовка игры видео частота", "выключение время таймер", "оттенок тепло кельвин rgb", "панель плавающая док избранное", "привычки обучение яркость", "автоматизация конструктор если правила", "сравнение тест rgb монитор", "пульт qr смартфон", "диагностика память cpu безопасный режим", "яркость группа связать курсор синхронизация поправка определить фон", "чёрный слой экран яркость ночь фильтр", "радиальное горячая клавиша быстрое меню", "видео фильм плеер браузер", "отдых глаза напоминание таймер", "история активность график яркости время", "монитор отчёт подключение ddc ошибки контраст резкость rgb hdmi питание", "github версия откат история проверка", "резерв экспорт xml восстановить", "версия обновления github"
    };

    void SetupPersonalization()
    {
        settings.Closing += (s, e) =>
        {
            if (closing || installing) return;
            e.Cancel = true;
            if (editing) CloseSettings();
        };
        settings.PreviewKeyDown += (s, e) =>
        {
            if (RecordKey(e)) return;
            if (e.Key == Key.Escape) { CloseSettings(); e.Handled = true; }
        };
        Get<Grid>("TitleArea").MouseLeftButtonDown += (s, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed) settings.DragMove();
        };
        On("CloseEditor", CloseSettings);
        foreach (var name in new[] { "Look", "Keys", "Idle", "Alerts", "Center", "AutoHz", "Clockwork", "Tint", "Dock", "Adapt", "Builder", "Lab", "Mobile", "System", "Group", "Shade", "Radial", "Video", "Break", "Stats", "Health", "Versions", "Tray", "About" })
            On(name + "Tab", () => OpenTab(name));
        var search = Get<TextBox>("Search");
        search.TextChanged += delegate
        {
            string query = search.Text.Trim().ToLowerInvariant();
            ShowSection("SearchHint", query.Length == 0);
            string first = null;
            for (int i = 0; i < pages.Length; i++)
            {
                bool match = (pageLabels[i].ToLowerInvariant() + " " + keywords[i]).Contains(query);
                if (match && first == null) first = pages[i];
                ShowSection(pages[i] + "Tab", match);
            }
            ShowSection("NoResults", first == null);
            if (query.Length > 0 && first != null) OpenTab(first);
        };

        string version = "Luma " + Releases.Installed.ToString(3);
        Get<TextBlock>("NavVersion").Text = Get<TextBlock>("BuildNumber").Text = version;
        using (var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("CHANGELOG.txt"))
        using (var reader = new System.IO.StreamReader(stream)) Get<TextBlock>("LocalNotes").Text = reader.ReadToEnd();
        foreach (var id in new[] { "Accent", "Sun" })
        {
            var field = Get<TextBox>(id + "Hex");
            field.TextChanged += delegate
            {
                ShowSection(id + "Hint", field.Text.Length == 0);
                PreviewLook();
            };
            On(id + "Reset", () => SetHex(id, ""));
            On(id + "Pick", delegate
            {
                using (var dlg = new Forms.ColorDialog { FullOpen = true, AnyColor = true })
                {
                    Color c = ColorOf(SelectedHex(id));
                    dlg.Color = System.Drawing.Color.FromArgb(c.R, c.G, c.B);
                    if (dlg.ShowDialog() == Forms.DialogResult.OK)
                        SetHex(id, "#" + (dlg.Color.ToArgb() & 0xFFFFFF).ToString("X6"));
                }
            });
        }
        Get<CheckBox>("Glass").Click += delegate
        {
            if (Get<CheckBox>("Glass").IsChecked == true && Get<Slider>("OpacityLevel").Value == 100)
                Get<Slider>("OpacityLevel").Value = 82;
        };
        foreach (var id in new[] { "Glass", "Shadow", "Animate", "SystemAccent", "Pinned", "Snap" })
            Get<CheckBox>(id).Click += delegate { PreviewLook(); };
        foreach (var id in new[] { "OpacityLevel", "Radius", "HideDelay" })
            Get<Slider>(id).ValueChanged += delegate { PreviewLook(); };
        On("ResetOrder", delegate { lookDraft.Order = Appearance.DefaultOrder.ToArray(); RenderOrder(); PreviewLook(); });
    }

    void StartEditor()
    {
        returnToPanel = win.IsVisible;
        visibilityToken++;
        win.BeginAnimation(UIElement.OpacityProperty, null);
        hideTimer.Stop();
        Get<TextBox>("Search").Text = "";
        var frame = Get<Border>("Surface");
        win.Hide();
        win.Content = null;
        Get<Viewbox>("Preview").Child = frame;
        if (returnToPanel || tray != null)
        {
            var area = SelectedArea();
            if (selectedMonitor != null && !selectedMonitor.Primary && double.IsNaN(settings.Left))
            {
                settings.WindowStartupLocation = WindowStartupLocation.Manual;
                settings.Left = area.Left + (area.Width - settings.Width)/2;
                settings.Top = area.Top + (area.Height - settings.Height)/2;
            }
            if (!double.IsNaN(settings.Left))
            {
                settings.Left = Clamp(settings.Left, area.Left, area.Right - settings.Width);
                settings.Top = Clamp(settings.Top, area.Top, area.Bottom - settings.Height);
            }
            settings.Show();
            settings.Activate();
        }
    }

    void FinishEditor()
    {
        settings.Hide();
        var preview = Get<Viewbox>("Preview");
        var frame = preview.Child;
        preview.Child = null;
        win.Content = frame;
        lookDraft = null;
        ApplyLook();
        if (returnToPanel && !closing) { ShowPanel(); win.Activate(); }
    }

    void BeginLook(Preferences options)
    {
        filling = true;
        lookDraft = options.Look.Copy();
        LoadVisualFields();
        Get<Slider>("HideDelay").Value = lookDraft.HideDelay;
        Get<CheckBox>("Pinned").IsChecked = lookDraft.Pinned;
        Get<CheckBox>("Snap").IsChecked = lookDraft.Snap;
    }

    void LoadVisualFields()
    {
        Get<TextBox>("AccentHex").Text = lookDraft.Accent;
        Get<TextBox>("SunHex").Text = lookDraft.Sun;
        Get<CheckBox>("SystemAccent").IsChecked = lookDraft.SystemAccent;
        Get<Slider>("OpacityLevel").Value = lookDraft.Opacity;
        Get<Slider>("Radius").Value = lookDraft.Radius;
        Get<CheckBox>("Glass").IsChecked = lookDraft.Glass;
        Get<CheckBox>("Shadow").IsChecked = lookDraft.Shadow;
        Get<CheckBox>("Animate").IsChecked = lookDraft.Animate;
    }

    void EndLook()
    {
        RenderOrder();
        RenderActions();
        filling = false;
        PreviewLook();
    }

    void ResetPage()
    {
        var defaults = new Preferences();
        var a = defaults.Look;
        filling = true;
        switch (activeTab)
        {
            case "Group": case "Shade": case "Radial": case "Video": case "Break": case "Stats":
                LoadStudio(defaults.Tools, activeTab); break;
            case "Adapt":
                Get<CheckBox>("Learn").IsChecked=Get<CheckBox>("AdaptOn").IsChecked=false; break;
            case "Rule": LoadRules(defaults); break;
            case "Profile": drafts.Clear(); EditProfile(null); break;
            case "Idle": LoadIdle(defaults.Extra); break;
            case "Panel":
                Get<CheckBox>("UseDial").IsChecked=false;
                Get<CheckBox>("SmartStatus").IsChecked = true;
                lookDraft.Mode = 0;
                lookDraft.Order = a.Order;
                foreach (var pair in sections) pair.Value.IsChecked = true;
                break;
            case "Look":
                lookDraft.Accent = lookDraft.Sun = "";
                lookDraft.SystemAccent = lookDraft.Shadow = lookDraft.Glass = false;
                lookDraft.Animate = true;
                lookDraft.Opacity = 100;
                lookDraft.Radius = a.Radius;
                lookDraft.Theme = 0;
                LoadVisualFields();
                break;
            case "Tray":
                Get<CheckBox>("Wheel").IsChecked = true;
                Get<Slider>("WheelStep").Value = defaults.WheelStep;
                lookDraft.Icon = 0;
                lookDraft.Bindings = a.Bindings;
                break;
            case "Versions": UpdateIntervals(12); break;
            case "Alerts":
                LoadOverlay(defaults.Extra);
                Get<CheckBox>("Indicator").IsChecked = Get<CheckBox>("NotifyProfiles").IsChecked =
                    Get<CheckBox>("NotifyReturn").IsChecked = true;
                SelectPosition(0);
                break;
            case "Keys":
                Get<CheckBox>("UseCommands").IsChecked=false;
                brighter = defaults.Brighter;
                dimmer = defaults.Dimmer;
                Get<CheckBox>("UseKeys").IsChecked = true;
                Get<Slider>("Step").Value = defaults.Step;
                Capture(null);
                break;
            case "General":
                lookDraft.Anchor = 0;
                Get<CheckBox>("Pinned").IsChecked = Get<CheckBox>("Snap").IsChecked = false;
                Get<Slider>("HideDelay").Value = 0;
                Get<CheckBox>("AutoHide").IsChecked = true;
                for (int i = 0; i < 3; i++) levelEditors[i].Value = defaults.Levels[i];
                break;
        }
        EndLook();
    }

    string SelectedHex(string id)
    {
        var text = Get<TextBox>(id + "Hex").Text.Trim();
        if (text != "" && Appearance.ValidHex(text)) return text;
        return "#" + (id == "Sun" ? paletteSun : paletteAccent).ToString().Substring(3);
    }

    void SetHex(string id, string hex)
    {
        if (id == "Accent") Get<CheckBox>("SystemAccent").IsChecked = false;
        Get<TextBox>(id + "Hex").Text = hex;
        PreviewLook();
    }

    void RenderSwatches()
    {
        foreach (string id in new[] { "Accent", "Sun" })
        {
            var field = Get<TextBox>(id + "Hex");
            bool system = id == "Accent" && lookDraft.SystemAccent;
            field.IsReadOnly = system;
            field.Opacity = system ? 0 : 1;
            ShowSection(id + "Hint", system || field.Text.Length == 0);
            Get<TextBlock>(id + "Hint").Text = system ? "#" + resolvedAccent.ToString().Substring(3) : SelectedHex(id);
            var row = Get<UniformGrid>(id + "Swatches");
            row.Children.Clear();
            foreach (string hex in new[] { "#86B4FF", "#BE95FF", "#6BDDA0", "#FFB54F", "#FF727D", "#F08DC1", "#FFFFFF" })
            {
                var b = Tile("", false, () => SetHex(id, hex));
                b.Background = new SolidColorBrush(ColorOf(hex));
                b.Foreground = new SolidColorBrush(Ink(ColorOf(hex)));
                b.Content = SelectedHex(id).Equals(hex, StringComparison.OrdinalIgnoreCase) ? "✓" : "";
                b.ToolTip = hex;
                b.Height = 25;
                row.Children.Add(b);
            }
        }
    }

    void Choices(string id, string[] titles, int selected, Action<int> set)
    {
        var group = Get<UniformGrid>(id);
        group.Children.Clear();
        for (int i = 0; i < titles.Length; i++)
        {
            int index = i;
            var tile = Tile(titles[i], i == selected, delegate { set(index); PreviewLook(); });
            if (i == selected) { tile.Background = Paint("#AFC4FF"); tile.Foreground = Paint("#142449"); }
            group.Children.Add(tile);
        }
    }

    bool ReadVisualFields()
    {
        string accent = Get<TextBox>("AccentHex").Text.Trim();
        string sun = Get<TextBox>("SunHex").Text.Trim();
        if (!Appearance.ValidHex(accent) || !Appearance.ValidHex(sun)) return false;
        lookDraft.Accent = accent;
        lookDraft.Sun = sun;
        lookDraft.SystemAccent = Get<CheckBox>("SystemAccent").IsChecked == true;
        lookDraft.Opacity = (int)Get<Slider>("OpacityLevel").Value;
        lookDraft.Radius = (int)Get<Slider>("Radius").Value;
        lookDraft.HideDelay = (int)Get<Slider>("HideDelay").Value;
        lookDraft.Shadow = Get<CheckBox>("Shadow").IsChecked == true;
        lookDraft.Animate = Get<CheckBox>("Animate").IsChecked == true;
        lookDraft.Glass = Get<CheckBox>("Glass").IsChecked == true;
        lookDraft.Snap = Get<CheckBox>("Snap").IsChecked == true;
        lookDraft.Pinned = Get<CheckBox>("Pinned").IsChecked == true;
        return true;
    }

    void PreviewLook()
    {
        if (!editing || filling || lookDraft == null || !ReadVisualFields()) return;
        ApplyTheme(lookDraft);
        Choices("Themes", Appearance.Themes, lookDraft.Theme, n => lookDraft.Theme = n);
        Choices("Modes", Appearance.Modes, lookDraft.Mode, n => lookDraft.Mode = n);
        Choices("Anchors", Appearance.Anchors, lookDraft.Anchor, n => lookDraft.Anchor = n);
        Choices("Icons", Appearance.Icons, lookDraft.Icon, n => lookDraft.Icon = n);
        RenderSwatches();
        LayoutPanel(lookDraft, CurrentHidden);
        ShowScheduleState(DateTime.Now);
        ShowSection("GlassHint", lookDraft.Glass);
        Get<TextBlock>("GlassHint").Text = lookDraft.Glass ?
            "Размытие применяется к окну виджета при поддержке Windows. Для эффекта уменьшите плотность фона." : "";
        Get<TextBlock>("PreviewHint").Text = Appearance.Themes[lookDraft.Theme] + "  ·  " + Appearance.Modes[lookDraft.Mode];
        UpdateIcon();
    }

    bool SaveLook(Preferences options)
    {
        if (!ReadVisualFields())
        {
            OpenTab("Look");
            Notice("Введите цвет в формате #RRGGBB или нажмите «Из темы».");
            return false;
        }
        if (!lookDraft.Bindings.Take(4).Contains(1))
        {
            OpenTab("Tray");
            Notice("Назначьте меню хотя бы на одну кнопку мыши.");
            return false;
        }
        options.Look = lookDraft.Copy();
        return true;
    }
}
