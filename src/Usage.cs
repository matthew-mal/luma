using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using System.Xml.Linq;
using Path = System.IO.Path;

partial class Luma
{
    internal sealed class Hour
    {
        public int Seconds, Samples, Total, Changes, Rested, Skipped, Finished;
        public readonly Dictionary<int,int> Rates=new Dictionary<int,int>();
        public readonly List<string> Events=new List<string>();
        public readonly Dictionary<string,int> Profiles = new Dictionary<string,int>();
        public void Add(int brightness, string name)
        {
            Seconds++;
            if (brightness >= 0 && brightness <= 100) { Samples++; Total += brightness; }
            if (name == "") return;
            if (!Profiles.ContainsKey(name)) Profiles[name] = 0;
            Profiles[name]++;
        }

        public XElement Xml(DateTime date)
        {
            return new XElement("hour", new XAttribute("date",date.Ticks), new XAttribute("seconds", Seconds),
                new XAttribute("samples",Samples), new XAttribute("sum",Total), new XAttribute("changes",Changes),
                new XAttribute("rest",Rested),new XAttribute("skip",Skipped),new XAttribute("done",Finished),
                Rates.Select(p=>new XElement("hz",new XAttribute("rate",p.Key),p.Value)),
                Events.Select(s=>new XElement("event",s)),
                Profiles.Select(p => new XElement("profile",new XAttribute("name",p.Key),p.Value)));
        }

        public static Hour Read(XElement x)
        {
            var h = new Hour { Seconds = Preferences.Number(x,"seconds",0,7200,0), Samples = Preferences.Number(x,"samples",0,7200,0),
                Total = Preferences.Number(x,"sum",0,720000,0), Changes = Preferences.Number(x,"changes",0,7200,0) };
            h.Rested=Preferences.Number(x,"rest",0,7200,0);
            h.Skipped=Preferences.Number(x,"skip",0,7200,0);
            h.Finished=Preferences.Number(x,"done",0,7200,0);
            h.Events.AddRange(x.Elements("event").Take(32).Select(v=>v.Value).Where(t=>t.Length<=48));
            foreach(var v in x.Elements("hz").Take(50))
            {
                int n,rate=Preferences.Number(v,"rate",1,5000,0);
                if (rate>0 && int.TryParse(v.Value,out n) && n>0 && n<=7200) h.Rates[rate]=n;
            }
            foreach (var p in x.Elements("profile").Take(100))
            {
                int n;
                string name = (string)p.Attribute("name");
                if (!string.IsNullOrEmpty(name) && name.Length <= 40 && int.TryParse(p.Value,out n) && n > 0 && n <= 7200)
                    h.Profiles[name] = n;
            }
            return h;
        }
    }

    readonly Dictionary<DateTime, Hour> history = new Dictionary<DateTime, Hour>();
    DateTime nextSave;
    bool usageDirty;
    int period;
    string HistoryFile { get { return Path.Combine(Path.GetDirectoryName(configPath),"activity.xml"); } }

    void LoadUsage()
    {
        try
        {
            if (!File.Exists(HistoryFile)) return;
            foreach (var x in Preferences.LoadXml(HistoryFile).Elements("hour"))
            {
                DateTime date = new DateTime((long)x.Attribute("date"));
                if (date >= DateTime.Today.AddDays(-30) && date < DateTime.Today.AddDays(1)) history[date] = Hour.Read(x);
                else usageDirty = true;
            }
        }
        catch (Exception) { LogEvent("Не удалось прочитать статистику"); }
    }

    Hour CurrentHour(DateTime now)
    {
        DateTime time = now.Date.AddHours(now.Hour);
        if (!history.ContainsKey(time)) history.Add(time,new Hour());
        usageDirty = true;
        return history[time];
    }

    void CountSwitch()
    {
        if (preferences.Tools.Stats) CurrentHour(DateTime.Now).Changes++;
    }

    void TrackUsage(DateTime now)
    {
        if (preferences.Tools.Stats && InactiveSeconds() < 60 && restingUntil == DateTime.MinValue)
        {
            var profile = activeOverride ?? manualProfile;
            string label = profile != null ? profile.Name : preferences.Plan.Enabled && pausedUntil <= now ? "Расписание" : "Вручную";
            var hour=CurrentHour(now);
            if (rates!=null && rates.Current>0)
            {
                int n;
                hour.Rates.TryGetValue(rates.Current,out n);
                hour.Rates[rates.Current]=n+1;
            }
            hour.Add(Get<TextBlock>("LightValue").Text.EndsWith("%") ? (int)light.Value : -1,label);
        }
        if (usageDirty && now >= nextSave)
        {
            nextSave = now.AddMinutes(2);
            SaveUsage();
        }
        if (editing && activeTab == "Stats" && now.Second % 10 == 0) DrawUsage();
    }

    void SaveUsage()
    {
        if (!usageDirty) return;
        try
        {
            foreach (var key in history.Keys.Where(d => d < DateTime.Today.AddDays(-30)).ToArray()) history.Remove(key);
            Directory.CreateDirectory(Path.GetDirectoryName(HistoryFile));
            string temp = HistoryFile + ".tmp";
            new XElement("activity", history.Select(x => x.Value.Xml(x.Key))).Save(temp);
            if (File.Exists(HistoryFile)) File.Replace(temp, HistoryFile, null);
            else File.Move(temp, HistoryFile);
            usageDirty = false;
        }
        catch (Exception) { LogEvent("Не удалось сохранить статистику"); }
    }

    void ClearUsage()
    {
        if (MessageBox.Show(settings,"Удалить всю локальную статистику?", "Luma", MessageBoxButton.YesNo,
            MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            File.Delete(HistoryFile);
            File.Delete(HistoryFile + ".tmp");
            history.Clear();
            usageDirty = false;
            DrawUsage();
        }
        catch (Exception) { Notice("Не удалось удалить статистику."); }
    }

    static string ElapsedLabel(int seconds)
    {
        return seconds < 60 ? seconds + " с" : seconds/3600 + " ч " + seconds/60%60 + " мин";
    }

    void DrawUsage()
    {
        Choices("Ranges", new[] { "Сегодня", "7 дней", "30 дней" },period,i => { period = i; DrawUsage(); });
        int count = period == 0 ? 24 : period == 1 ? 7 : 30;
        DateTime start = period == 0 ? DateTime.Today : DateTime.Today.AddDays(1-count);
        var samples = history.Where(x => x.Key >= start && x.Key < DateTime.Today.AddDays(1)).ToList();
        var values = samples.Select(x => x.Value).ToList();
        int weight = values.Sum(h => h.Samples);
        Get<TextBlock>("UsageSummary").Text = "Активность   ·   " + ElapsedLabel(values.Sum(h => h.Seconds)) +
            "\nСредняя яркость   ·   " + (weight == 0 ? "—" : Math.Round(values.Sum(h => h.Total)/(double)weight) + "%") +
            "\nАвтопереключения   ·   " + values.Sum(h => h.Changes);
        DrawInsights(start);
        var chart = Get<Canvas>("UsageChart");
        chart.Children.Clear();
        for (int i=0;i<count;i++)
        {
            var rows = samples.Where(x => (period == 0 ? x.Key.Hour : (x.Key-start).Days) == i).Select(x=>x.Value).ToList();
            int valid = rows.Sum(h => h.Samples);
            double level = valid == 0 ? 0 : rows.Sum(h => h.Total)/(double)valid;
            string title = period == 0 ? i + ":00" : start.AddDays(i).ToString("dd.MM");
            var bar = new Border { Background = Paint(valid == 0 ? "#454C5D" : "#FFCB6D"), CornerRadius = new CornerRadius(3),
                Width = 340.0/count-3, Height = Math.Max(3,Math.Min(96,level*.96)),
                ToolTip = title + " · " + (valid == 0 ? "нет данных" : Math.Round(level) + "%") };
            bar.MouseLeftButtonUp+=delegate {Get<TextBlock>("PointInfo").Text=bar.ToolTip+" · "+ElapsedLabel(rows.Sum(h=>h.Seconds));};
            Canvas.SetLeft(bar,i*340.0/count+1.5);
            Canvas.SetBottom(bar,0);
            chart.Children.Add(bar);
        }
        Get<TextBlock>("UsageAxis").Text = period == 0 ? "00:00   —   23:59   ·   по часам" :
            start.ToString("dd.MM") + "   —   " + DateTime.Today.ToString("dd.MM") + "   ·   по дням";
        Get<TextBlock>("UsageProfiles").Text = values.Count == 0 ? "За этот период данных пока нет." :
            string.Join("\n",values.SelectMany(h => h.Profiles).GroupBy(p => p.Key).OrderByDescending(a => a.Sum(p => p.Value))
                .Select(a => a.Key + "   ·   " + ElapsedLabel(a.Sum(p => p.Value))));
    }
}
