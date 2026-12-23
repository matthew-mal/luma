using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

partial class Luma
{
    readonly Dictionary<int, CheckBox> sections = new Dictionary<int, CheckBox>();
    int indicatorPosition;

    void SetupPanelOptions()
    {
        On("PanelTab", () => OpenTab("Panel"));
        On("PreviewIndicator", () => ShowIndicator((int)light.Value, indicatorPosition, true));
        Section(Preferences.Activity, "Активный профиль и ночь");
        Section(Preferences.Brightness, "Яркость");
        Section(Preferences.Presets, "Пресеты яркости");
        Section(Preferences.ProfileBar, "Сохранённые профили");
        Section(Preferences.Clock, "Строка состояния и пауза");
        Section(Preferences.Colors, "Цветовая температура");
        Section(Preferences.Frequency, "Частота обновления");
        Section(Preferences.Language, "Язык меню монитора");
        Get<ScrollViewer>("MainScroll").MaxHeight = Math.Max(200, SystemParameters.WorkArea.Height - 90);
    }

    void Section(int flag, string title)
    {
        var box = new CheckBox { Content = title };
        sections.Add(flag, box);
        box.Click += delegate { PreviewLook(); };
    }

    void ShowPanelOptions(Preferences options)
    {
        Get<CheckBox>("Wheel").IsChecked = options.Wheel;
        Get<Slider>("WheelStep").Value = options.WheelStep;
        Get<CheckBox>("Indicator").IsChecked = options.Indicator;
        SelectPosition(options.Position);
        foreach (var item in sections) item.Value.IsChecked = options.Visible(item.Key);
    }

    void SelectPosition(int position)
    {
        indicatorPosition = position;
        if (editing) overlayX = overlayY = -1;
        var grid = Get<UniformGrid>("Positions");
        grid.Children.Clear();
        string[] labels = { "Снизу", "Сверху", "По центру" };
        for (int i = 0; i < labels.Length; i++)
        {
            int index = i;
            grid.Children.Add(Tile(labels[i], i == position, () => SelectPosition(index)));
        }
    }

    void ReadPanelOptions(Preferences options)
    {
        options.Wheel = Get<CheckBox>("Wheel").IsChecked == true;
        options.WheelStep = (int)Get<Slider>("WheelStep").Value;
        options.Indicator = Get<CheckBox>("Indicator").IsChecked == true;
        options.Position = indicatorPosition;
        foreach (var item in sections)
            if (item.Value.IsChecked != true) options.Hidden |= item.Key;
    }

    void RenderPanel()
    {
        RenderProfiles();
        RenderMode();
        ShowSection("Presets", preferences.Visible(Preferences.Presets));
        ShowSection("ProfileBar", preferences.Visible(Preferences.ProfileBar) && preferences.Profiles.Count > 0);
        ShowSection("ColorBlock", preferences.Visible(Preferences.Colors));
        ShowSection("RateBlock", preferences.Visible(Preferences.Frequency));
        ShowSection("LanguageBlock", preferences.Visible(Preferences.Language));
        ShowSection("ExtraDivider", preferences.Visible(Preferences.Frequency) || preferences.Visible(Preferences.Language));
        Get<Grid>("BrightnessRow").ToolTip = "Шаг колёсика — " + preferences.WheelStep + "%";
        ShowScheduleState(DateTime.Now);
        LayoutPanel(preferences.Look, preferences.Hidden);
    }

    void ShowSection(string name, bool show)
    {
        Get<UIElement>(name).Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }
}
