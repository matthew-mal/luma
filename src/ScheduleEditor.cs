using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

partial class Luma
{
    sealed class ScheduleRow
    {
        public TextBox Time;
        public Slider Level;
        public Button Remove;
    }

    readonly List<ScheduleRow> scheduleRows = new List<ScheduleRow>();
    bool loadingSchedule;

    void SetupScheduleEditor()
    {
        On("GeneralTab", () => SelectTab(false));
        On("ScheduleTab", () => SelectTab(true));
        On("AddPoint", AddPoint);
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
        Get<Button>("Defaults").ToolTip = section == "Profile" ? "Очистить список профилей после сохранения" :
            "Сбросить текущую вкладку, не меняя автозапуск";
        foreach (string name in new[] { "General", "Schedule", "Profile", "Panel" })
        {
            bool active = name == section;
            Get<StackPanel>(name + "Options").Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            var tab = Get<Button>(name + "Tab");
            tab.Background = Paint(active ? "#AFC4FF" : "#2B303B");
            tab.Foreground = Paint(active ? "#142449" : "#E1E5EF");
            tab.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
        }
        Get<ScrollViewer>("PreferencesPage").ScrollToTop();
    }

    void LoadScheduleEditor(Schedule plan)
    {
        loadingSchedule = true;
        scheduleRows.Clear();
        Get<StackPanel>("ScheduleRows").Children.Clear();
        Get<CheckBox>("UseSchedule").IsChecked = plan.Enabled;
        Get<Slider>("FadeMinutes").Value = plan.FadeMinutes;
        foreach (var point in plan.Points) AddRow(point.Time, point.Level);
        loadingSchedule = false;
        PreviewSchedule();
    }

    Schedule ReadScheduleEditor()
    {
        return new Schedule(Get<CheckBox>("UseSchedule").IsChecked == true,
            (int)Get<Slider>("FadeMinutes").Value, scheduleRows.Select(r =>
                new Schedule.Point(Schedule.Parse(r.Time.Text), (int)r.Level.Value)));
    }

    void AddPoint()
    {
        if (scheduleRows.Count >= Schedule.Limit) return;
        try
        {
            var plan = ReadScheduleEditor();
            var widest = plan.Points.Select(p => DateTime.Today.AddMinutes(p.Minute))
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

    void AddRow(string time, int level)
    {
        var grid = new Grid { Height = 37 };
        foreach (int width in new[] { 70, 0, 46, 31 })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width == 0 ?
                new GridLength(1, GridUnitType.Star) : new GridLength(width) });
        var row = new ScheduleRow {
            Time = new TextBox { Text = time, MaxLength = 5, Width = 59, Height = 28, FontSize = 14,
                VerticalContentAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center,
                Background = Paint("#2B303B"), BorderBrush = Paint("#465269"), Foreground = Brushes.White,
                CaretBrush = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left },
            Level = new Slider { Maximum = 100, Value = level, Foreground = Paint("#FFCB6D") },
            Remove = new Button { Content = "×", Height = 26, Width = 26, Margin = new Thickness(0),
                Foreground = Paint("#B6BFCE"), HorizontalAlignment = HorizontalAlignment.Right, ToolTip = "Удалить время" }
        };
        var number = new TextBlock { Text = level + "%", Foreground = row.Level.Foreground, FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        System.Windows.Automation.AutomationProperties.SetName(row.Time, "Начало перехода");
        System.Windows.Automation.AutomationProperties.SetName(row.Level, "Яркость");
        row.Time.TextChanged += delegate { PreviewSchedule(); };
        row.Time.GotKeyboardFocus += delegate { row.Time.SelectAll(); };
        row.Level.ValueChanged += delegate { number.Text = (int)row.Level.Value + "%"; PreviewSchedule(); };
        row.Remove.Click += delegate
        {
            if (scheduleRows.Count <= 2) return;
            scheduleRows.Remove(row);
            Get<StackPanel>("ScheduleRows").Children.Remove(grid);
            PreviewSchedule();
        };
        int i = 0;
        foreach (UIElement element in new UIElement[] { row.Time, row.Level, number, row.Remove })
        {
            Grid.SetColumn(element, i++);
            grid.Children.Add(element);
        }
        scheduleRows.Add(row);
        Get<StackPanel>("ScheduleRows").Children.Add(grid);
    }

    void PreviewSchedule()
    {
        if (loadingSchedule) return;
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
            hint.Text = plan.Enabled ? "Для паузы на 30, 60 или 120 минут нажмите «Пауза» на главной панели." :
                "Расписание выключено. Можно настроить его заранее.";
            hint.Foreground = Paint("#B6BFCE");
            DrawCurve(canvas, plan);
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
        marker.X1 = marker.X2 = now.TimeOfDay.TotalMinutes * 308 / 1440;
        marker.ToolTip = "Сейчас " + now.ToString("HH:mm");
        Get<TextBlock>("ClockLabel").Text = "Сейчас " + now.ToString("HH:mm");
    }

    static void DrawCurve(Canvas canvas, Schedule plan)
    {
        var line = new Polyline { Stroke = Paint("#FFCB6D"), StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round };
        var fill = new Polygon { Fill = new LinearGradientBrush(Color.FromArgb(70, 255, 192, 90),
            Color.FromArgb(3, 255, 192, 90), 90) };
        var day = DateTime.Today;
        var times = new SortedSet<DateTime> { day, day.AddDays(1) };
        for (int i = 0; i <= 4; i++)
            canvas.Children.Add(new Line { X1 = i*77, X2 = i*77, Y1 = 0, Y2 = 65, Stroke = Paint("#39404F") });
        foreach (var p in plan.Points)
        {
            var start = day.AddMinutes(p.Minute);
            times.Add(start);
            if (plan.FadeMinutes == 0)
                times.Add((p.Minute == 0 ? day.AddDays(1) : start).AddTicks(-1));
            var end = plan.End(start);
            times.Add(end >= day.AddDays(1) ? end.AddDays(-1) : end);
        }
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
        foreach (var p in plan.Points)
        {
            double x = plan.End(day.AddMinutes(p.Minute)).TimeOfDay.TotalMinutes * 308 / 1440;
            var dot = new Ellipse { Width = 7, Height = 7, Fill = line.Stroke,
                ToolTip = p.Time + " → " + p.Level + "%" };
            Canvas.SetLeft(dot, Math.Max(0, Math.Min(301, x - 3.5)));
            Canvas.SetTop(dot, 56.5 - p.Level * .55);
            canvas.Children.Add(dot);
        }
    }
}
