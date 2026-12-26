using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

partial class Luma
{
    sealed class ScheduleRow
    {
        public TextBox Time, Offset;
        public int Kind;
        public StackPanel SolarLine;
        public Slider Level;
        public int Color;
        public Button Remove;
    }

    readonly List<ScheduleRow> scheduleRows = new List<ScheduleRow>();
    bool loadingSchedule;
    Schedule[] week;
    int selectedDay;
    static readonly string[] weekdays = { "Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Вс" };

    void SetupScheduleEditor()
    {
        On("City", delegate
        {
            var menu = new ContextMenu();
            foreach (var city in Sun.Cities)
            {
                var item = new MenuItem { Header = city.Key };
                item.Click += delegate { SetCity(city.Value); };
                menu.Items.Add(item);
            }
            menu.PlacementTarget = Get<Button>("City");
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        });
        Get<CheckBox>("Solar").Click += delegate { PreviewSchedule(); };
        foreach (var id in new[] { "Lat", "Lon" })
            Get<TextBox>(id).TextChanged += delegate { if (!loadingSchedule) PreviewSchedule(); };
        On("GeneralTab", () => SelectTab(false));
        On("ScheduleTab", () => SelectTab(true));
        On("AddPoint", AddPoint);
        On("WeekToggle", ToggleWeek);
        On("CopyWeekdays", () => CopyDays(0, 5));
        On("CopyWeekend", () => CopyDays(5, 7));
        On("CopyTomorrow", () => CopyDays((selectedDay + 1) % 7, (selectedDay + 1) % 7 + 1));
        Get<Slider>("FadeMinutes").ValueChanged += delegate { PreviewSchedule(); };
        Get<CheckBox>("UseSchedule").Checked += delegate { PreviewSchedule(); };
        Get<CheckBox>("UseSchedule").Unchecked += delegate { PreviewSchedule(); };
    }

    string activeTab;

    void SelectTab(bool schedule) { OpenTab(schedule ? "Schedule" : "General"); }

    void OpenTab(string section)
    {
        Capture(null);
        activeTab = section;
        if(section=="AutoHz") RenderRatePolicy();
        if(section=="Clockwork") DrawTimers();
        if(section=="Center") DrawCenter();
        if(section=="Adapt") DrawSuggestions();
        if(section=="Tint") ShowTint();
        if (section=="Builder") RenderConditions();
        if (section=="Adapt") DrawLearning();
        if (section=="System") ShowHealth();
        if (section=="Mobile") ShowPhone();
        if (section=="Lab") ShowImages();
        ShowSection("Defaults", section != "Files" && section != "About" && section != "Health" && !new[]{"Mobile","Builder","System","Lab","Center","Clockwork","AutoHz","Tint","Dock"}.Contains(section));
        if (section == "Rule") RenderRules();
        if (section == "Health") ShowReport();
        if (section == "Video") CinemaChoices();
        if (section == "Radial") RingChoices();
        if (section == "Stats") DrawUsage();
        Get<Button>(section + "Tab").BringIntoView();
        if (section == "Versions") ShowVersions();
        Get<Button>("Defaults").ToolTip = section == "Profile" ? "Очистить список профилей после сохранения" :
            "Сбросить текущую вкладку, не меняя автозапуск";
        foreach (string name in pages)
        {
            bool active = name == section;
            Get<StackPanel>(name + "Options").Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            var tab = Get<Button>(name + "Tab");
            tab.Background = active ? Paint("#AFC4FF") : Brushes.Transparent;
            tab.Foreground = Paint(active ? "#142449" : "#E1E5EF");
            tab.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
        }
        Get<TextBlock>("PageTitle").Text = pageLabels[Array.IndexOf(pages, section)];
        Get<ScrollViewer>("PreferencesPage").ScrollToTop();
        FadeIn(Get<StackPanel>(section + "Options"));
    }

    void LoadScheduleEditor(Schedule plan)
    {
        loadingSchedule = true;
        Get<CheckBox>("Solar").IsChecked = plan.Location != null;
        SetCity(plan.Location ?? Sun.Cities["Москва"]);
        week = plan.Days == null ? null : plan.Days.ToArray();
        selectedDay = Schedule.Weekday(DateTime.Today);
        ShowDay(plan.Day(DateTime.Today), plan.Enabled);
    }

    void ToggleWeek()
    {
        try
        {
            var day = ReadDay();
            week = week == null ? Enumerable.Repeat(day, 7).ToArray() : null;
            ShowDay(day, day.Enabled);
        }
        catch (ArgumentException e) { Notice(e.Message); }
    }

    void CopyDays(int first, int end)
    {
        try
        {
            Schedule day = ReadDay();
            for (int i = first; i < end; i++) week[i] = day;
            Notice("Скопировано в " + string.Join(", ", weekdays.Skip(first).Take(end-first)) + ". Нажмите «Сохранить».");
        }
        catch (ArgumentException e) { Notice(e.Message); }
    }

    void SelectDay(int index)
    {
        try
        {
            week[selectedDay] = ReadDay();
            selectedDay = index;
            ShowDay(week[index], Get<CheckBox>("UseSchedule").IsChecked == true);
            Notice(null);
        }
        catch (ArgumentException e) { Notice(e.Message); }
    }

    void ShowDay(Schedule plan, bool enabled)
    {
        ShowSection("WeekControls", week != null);
        Get<Button>("WeekToggle").Content = week == null ? "Настроить по дням недели" : "Применить этот день ко всей неделе";
        var grid = Get<UniformGrid>("DayChoices");
        grid.Children.Clear();
        for (int i = 0; i < 7; i++)
        {
            int index = i;
            grid.Children.Add(Tile(weekdays[i], i == selectedDay, () => SelectDay(index)));
        }
        loadingSchedule = true;
        scheduleRows.Clear();
        Get<StackPanel>("ScheduleRows").Children.Clear();
        Get<CheckBox>("UseSchedule").IsChecked = enabled;
        Get<Slider>("FadeMinutes").Value = plan.FadeMinutes;
        foreach (var point in plan.Points) AddRow(point.Time, point.Level, point.Color, point.Kind, point.Offset);
        loadingSchedule = false;
        PreviewSchedule();
    }

    void SetCity(Sun place)
    {
        Get<TextBox>("Lat").Text = place.Latitude.ToString("R");
        Get<TextBox>("Lon").Text = place.Longitude.ToString("R");
    }

    bool Solar { get { return Get<CheckBox>("Solar").IsChecked == true; } }

    Schedule ReadScheduleEditor()
    {
        var day = ReadDay();
        if (week == null) return day;
        week[selectedDay] = day;
        return new Schedule(day.Enabled, week.Select(d => new Schedule(day.Enabled, d.FadeMinutes,
            d.Points.Select(p => Solar ? p : new Schedule.Point(p.Minute, p.Level, p.Color)))).ToArray()) { Location = day.Location };
    }

    Schedule ReadDay()
    {
        var place = Solar ? new Sun(Sun.Coordinate(Get<TextBox>("Lat").Text), Sun.Coordinate(Get<TextBox>("Lon").Text)) : null;
        return new Schedule(Get<CheckBox>("UseSchedule").IsChecked == true,
            (int)Get<Slider>("FadeMinutes").Value, scheduleRows.Select(r =>
            {
                int offset = 0;
                if (Solar && r.Kind != 0 && !int.TryParse(r.Offset.Text, out offset))
                    throw new ArgumentException("Введите смещение в минутах.");
                return new Schedule.Point(Schedule.Parse(r.Time.Text), (int)r.Level.Value, r.Color, Solar ? r.Kind : 0, offset);
            })) { Location = place };
    }

    void AddPoint()
    {
        if (scheduleRows.Count >= Schedule.Limit) return;
        try
        {
            var plan = ReadDay();
            var widest = plan.Resolved(DateTime.Today).DefaultIfEmpty(new Schedule.Point(0,0)).Select(p => DateTime.Today.AddMinutes(p.Minute))
                .OrderByDescending(t => (plan.Next(t) - t).TotalMinutes).First();
            var middle = widest.AddMinutes(Math.Floor((plan.Next(widest) - widest).TotalMinutes / 2));
            AddRow(Schedule.Format(middle.Hour * 60 + middle.Minute), plan.LevelAt(middle));
            PreviewSchedule();
            Get<ScrollViewer>("PreferencesPage").ScrollToBottom();
            var box = scheduleRows.Last().Time;
            box.Focus();
            box.SelectAll();
        }
        catch (ArgumentException e) { Notice(e.Message); }
    }

    void AddRow(string time, int level, int mode = 0, int kind = 0, int offset = 0)
    {
        var grid = new Grid { Height = 37 };
        foreach (int width in new[] { 64, 0, 41, 82, 28 })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width == 0 ?
                new GridLength(1, GridUnitType.Star) : new GridLength(width) });
        var row = new ScheduleRow {
            Color = mode, Kind = kind,
            Offset = new TextBox { Text = offset.ToString(), MaxLength = 4, Width = 49, VerticalContentAlignment = VerticalAlignment.Center,
                Background = Paint("#2B303B"), Foreground = Paint("#F6F7FC"), CaretBrush = Paint("#F6F7FC"),
                TextAlignment = TextAlignment.Center, ToolTip = "Смещение от −360 до 360 минут" },
            Time = new TextBox { Text = time, MaxLength = 5, Width = 59, Height = 28, FontSize = 14,
                VerticalContentAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center,
                Background = Paint("#2B303B"), BorderBrush = Paint("#465269"), Foreground = Paint("#F6F7FC"),
                CaretBrush = Paint("#F6F7FC"), HorizontalAlignment = HorizontalAlignment.Left },
            Level = new Slider { Maximum = 100, Value = level, Foreground = Paint("#FFCB6D") },
            Remove = new Button { Content = "×", Height = 26, Width = 26, Margin = new Thickness(0),
                Foreground = Paint("#B6BFCE"), HorizontalAlignment = HorizontalAlignment.Right, ToolTip = "Удалить время" }
        };
        var number = new TextBlock { Text = level + "%", Foreground = row.Level.Foreground, FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        System.Windows.Automation.AutomationProperties.SetName(row.Time, "Начало перехода");
        System.Windows.Automation.AutomationProperties.SetName(row.Level, "Яркость");
        var colorButton = new Button { Height = 27, FontSize = 12, Margin = new Thickness(4,0,2,0),
            ToolTip = "Цвет при переходе. «Пропуск» оставляет текущий режим." };
        Action render = delegate
        {
            colorButton.Content = row.Color == 0 ? "Пропуск" : colors[row.Color].Content;
            colorButton.Foreground = Paint(row.Color == 0 ? "#B6BFCE" : row.Color == 4 ? "#FFCB6D" : "#B7CBFF");
        };
        render();
        colorButton.IsEnabled = ExtendedControls;
        if (!ExtendedControls) colorButton.Content = "—";
        colorButton.Click += delegate
        {
            int index = Array.IndexOf(profileColors, row.Color);
            row.Color = profileColors[(index + 1) % profileColors.Length];
            render();
            PreviewSchedule();
        };
        row.Time.TextChanged += delegate { PreviewSchedule(); };
        row.Time.GotKeyboardFocus += delegate { row.Time.SelectAll(); };
        row.Level.ValueChanged += delegate { number.Text = (int)row.Level.Value + "%"; PreviewSchedule(); };
        var group = new StackPanel();
        group.Children.Add(grid);
        var line = row.SolarLine = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0,0,0,5) };
        group.Children.Add(line);
        var anchor = new Button { Width = 100, Height = 26, Margin = new Thickness(0,0,8,0), FontSize = 12 };
        var unit = new TextBlock { Text = "мин", Margin = new Thickness(6,0,0,0), VerticalAlignment = VerticalAlignment.Center };
        line.Children.Add(anchor);
        line.Children.Add(row.Offset);
        line.Children.Add(unit);
        Action update = delegate
        {
            anchor.Content = new[] { "Часы", "Восход", "Закат" }[row.Kind] + "  ↻";
            row.Time.ToolTip = row.Kind == 0 ? "Начало перехода" : "Резервное время для полярного дня и ночи";
            unit.Visibility = row.Offset.Visibility = row.Kind == 0 ? Visibility.Collapsed : Visibility.Visible;
        };
        update();
        anchor.Click += delegate { row.Kind = (row.Kind + 1) % 3; update(); PreviewSchedule(); };
        row.Offset.TextChanged += delegate { PreviewSchedule(); };
        row.Remove.Click += delegate
        {
            if (scheduleRows.Count <= 2) return;
            scheduleRows.Remove(row);
            Get<StackPanel>("ScheduleRows").Children.Remove(group);
            PreviewSchedule();
        };
        int i = 0;
        foreach (UIElement element in new UIElement[] { row.Time, row.Level, number, colorButton, row.Remove })
        {
            Grid.SetColumn(element, i++);
            grid.Children.Add(element);
        }
        scheduleRows.Add(row);
        Get<StackPanel>("ScheduleRows").Children.Add(group);
    }

    void PreviewSchedule()
    {
        if (loadingSchedule) return;
        ShowSection("SunFields", Solar);
        ShowSection("SunTimes", Solar);
        Get<TextBlock>("SunTimes").Text = "";
        foreach (var row in scheduleRows) row.SolarLine.Visibility = Solar ? Visibility.Visible : Visibility.Collapsed;
        int fadeMinutes = (int)Get<Slider>("FadeMinutes").Value;
        Get<TextBlock>("FadeValue").Text = fadeMinutes == 0 ? "Сразу" : fadeMinutes + " мин";
        Get<Button>("AddPoint").IsEnabled = scheduleRows.Count < Schedule.Limit;
        foreach (var row in scheduleRows) row.Remove.IsEnabled = scheduleRows.Count > 2;
        var hint = Get<TextBlock>("PlanHint");
        var canvas = Get<Canvas>("Curve");
        canvas.Children.Clear();
        try
        {
            Schedule plan = ReadScheduleEditor();
            hint.Text = plan.Enabled ? "На главной панели можно приостановить расписание на время или до завтра." :
                "Расписание выключено. Можно настроить его заранее.";
            hint.Foreground = Paint("#B6BFCE");
            var date = DateTime.Today.AddDays(selectedDay - Schedule.Weekday(DateTime.Today));
            if (Solar)
            {
                var place = plan.Location;
                Get<Button>("City").Content = (Sun.Cities.FirstOrDefault(c => c.Value.Latitude == place.Latitude &&
                    c.Value.Longitude == place.Longitude).Key ?? "Свои координаты") + "   ▾";
                Get<TextBlock>("SunTimes").Text = place.Summary(date);
                foreach (int kind in new[] { 1, 2 })
                {
                    int? minute = place.Minute(date, kind);
                    if (!minute.HasValue) continue;
                    double x = minute.Value * 308.0 / 1440;
                    canvas.Children.Add(new Line { X1 = x, X2 = x, Y1 = 0, Y2 = 65, Stroke = Paint("#FFCB6D"), Opacity = .8 });
                }
            }
            DrawCurve(canvas, plan, date);
            MarkTime();
        }
        catch (ArgumentException e)
        {
            hint.Text = e.Message;
            hint.Foreground = Paint("#FFD18A");
        }
    }

    void MarkTime()
    {
        var canvas = Get<Canvas>("Curve");
        if (canvas.Children.Count == 0) return;
        var marker = canvas.Tag as Line;
        if (marker == null)
        {
            marker = new Line { Y1 = 0, Y2 = 65, Stroke = Paint("#B7CBFF"), StrokeThickness = 1.5,
                StrokeDashArray = new DoubleCollection { 3, 2 } };
            canvas.Tag = marker;
        }
        if (!canvas.Children.Contains(marker)) canvas.Children.Add(marker);
        var now = DateTime.Now;
        marker.Visibility = week == null || selectedDay == Schedule.Weekday(now) ? Visibility.Visible : Visibility.Hidden;
        marker.X1 = marker.X2 = now.TimeOfDay.TotalMinutes * 308 / 1440;
        marker.ToolTip = "Сейчас " + now.ToString("HH:mm");
        Get<TextBlock>("ClockLabel").Text = marker.Visibility == Visibility.Visible ? "Сейчас " + now.ToString("HH:mm") : "График на " + weekdays[selectedDay];
    }

    void DrawCurve(Canvas canvas, Schedule plan, DateTime day)
    {
        var line = new Polyline { Stroke = Paint("#FFCB6D"), StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round };
        var fill = new Polygon { Fill = new LinearGradientBrush(Color.FromArgb(70, 255, 192, 90),
            Color.FromArgb(3, 255, 192, 90), 90) };
        var points = plan.Resolved(day);
        var times = new SortedSet<DateTime> { day, day.AddDays(1) };
        for (int i = 0; i <= 4; i++)
            canvas.Children.Add(new Line { X1 = i*77, X2 = i*77, Y1 = 0, Y2 = 65, Stroke = Paint("#39404F") });
        var previousEnd = plan.End(day.AddTicks(-1));
        if (previousEnd > day) times.Add(previousEnd);
        foreach (var p in points)
        {
            var start = day.AddMinutes(p.Minute);
            times.Add(start);
            if (plan.Duration(start) == 0 && p.Minute > 0) times.Add(start.AddTicks(-1));
            var end = plan.End(start);
            if (end < day.AddDays(1)) times.Add(end);
        }
        times.Add(day.AddDays(1).AddTicks(-1));
        fill.Points.Add(new Point(0,65));
        foreach (var t in times)
        {
            var xy = new Point((t-day).TotalMinutes * 308 / 1440, 60 - plan.LevelAt(t) * .55);
            line.Points.Add(xy);
            fill.Points.Add(xy);
        }
        fill.Points.Add(new Point(308,65));
        canvas.Children.Add(fill);
        canvas.Children.Add(line);
        foreach (var p in points)
        {
            DateTime end = plan.End(day.AddMinutes(p.Minute));
            if (end >= day.AddDays(1)) continue;
            double x = (end - day).TotalMinutes * 308 / 1440;
            var dot = new Ellipse { Width = 7, Height = 7, Fill = line.Stroke,
                ToolTip = p.Time + " → " + p.Level + "%" };
            Canvas.SetLeft(dot, Math.Max(0, Math.Min(301, x - 3.5)));
            Canvas.SetTop(dot, 56.5 - p.Level * .55);
            canvas.Children.Add(dot);
        }
    }
}
