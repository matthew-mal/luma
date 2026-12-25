using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

partial class Luma
{
    readonly Queue<string> events = new Queue<string>();
    bool ddc;

    void LogEvent(string text)
    {
        if (events.Count == 30) events.Dequeue();
        events.Enqueue(DateTime.Now.ToString("HH:mm:ss") + "   " + text);
        if (editing && activeTab == "Health") ShowReport();
    }

    void ShowReport()
    {
        var modes = rates;
        string screen = modes == null ? "Режим Windows недоступен" :
            modes.Resolution + "  ·  " + modes.Current + " Гц\nДоступно  ·  " + string.Join(", ", modes.Options) + " Гц";
        var features = new List<string>();
        if (ddc && light.IsEnabled) features.Add("яркость");
        if (ddc && color >= 0) features.Add("цвет");
        if (ddc && language >= 0) features.Add("язык меню");
        Get<TextBlock>("Report").Text = "Luma " + Releases.Installed.ToString(3) + "\n" + screen +
            "\nDDC/CI  ·  " + (ddc ? "подключено" : "нет ответа") +
            "\nДоступно по DDC/CI  ·  " + (features.Count == 0 ? "—" : string.Join(", ", features));
        Get<TextBlock>("EventList").Text = events.Count == 0 ? "Событий пока нет" : string.Join("\n", events.Reverse());
    }

    void SetupExtras()
    {
        Get<CheckBox>("SmartStatus").Click += delegate { PreviewLook(); };
        On("Reconnect", delegate
        {
            if (busy) { Notice("Дождитесь завершения операции."); return; }
            Get<TextBlock>("Report").Text = "Чтение параметров…";
            Refresh();
        });
        On("CopyReport", delegate
        {
            try
            {
                Clipboard.SetText(Get<TextBlock>("ScreenReport").Text + "\n" + Get<TextBlock>("Report").Text);
                Notice("Отчёт скопирован.");
            }
            catch (Exception) { Notice("Буфер обмена недоступен."); }
        });
        Get<Slider>("Duration").ValueChanged += delegate
        {
            Get<TextBlock>("DurationLabel").Text = (Get<Slider>("Duration").Value / 10).ToString("0.0") + " с";
        };
        SetupVersions();
    }

    void LoadExtras(Comfort o)
    {
        Get<CheckBox>("SmartStatus").IsChecked = o.Status;
        LoadOverlay(o);
        UpdateIntervals(o.Hours);
    }

    void ReadExtras(Comfort o)
    {
        o.Status = Get<CheckBox>("SmartStatus").IsChecked == true;
        ReadOverlay(o);
        o.Hours = intervalDraft;
    }
}
