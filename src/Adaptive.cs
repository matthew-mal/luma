using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using Path=System.IO.Path;

sealed partial class Habits
{
    internal readonly Dictionary<DateTime,int> Samples=new Dictionary<DateTime,int>();
    static bool Weekend(DateTime t) { return Schedule.Weekday(t)>=5; }
    public void Add(DateTime time,int level)
    {
        if (level<0 || level>100) return;
        Samples[time.Date.AddHours(time.Hour)]=level;
        foreach (var t in Samples.Keys.Where(t=>t<time.Date.AddDays(-55)).ToArray()) Samples.Remove(t);
    }
    public int Days(DateTime now)
    {
        return Samples.Keys.Where(t=>Weekend(t)==Weekend(now)).Select(t=>t.Date).Distinct().Count();
    }
    public int Level(DateTime now)
    {
        var series=Samples.Where(p=>Weekend(p.Key)==Weekend(now)).GroupBy(p=>p.Key.Hour)
            .ToDictionary(g=>g.Key,g=>g.Average(p=>p.Value));
        foreach(var point in Fixed.Where(p=>p.Key/24==(Weekend(now)?1:0))) series[point.Key%24]=point.Value;
        if (series.Count==0) return -1;
        int a=now.Hour,b=a+1;
        while (!series.ContainsKey((a+24)%24)) a--;
        while (!series.ContainsKey(b%24)) b++;
        double left=series[(a+24)%24],right=series[b%24];
        return (int)Math.Round(left+(right-left)*(now.TimeOfDay.TotalHours-a)/(b-a));
    }
    public XElement Xml()
    {
        return new XElement("habits",Details(),Samples.Select(x=>new XElement("point",new XAttribute("time",x.Key.Ticks),x.Value)));
    }
    public void Load(XElement xml,DateTime now)
    {
        if(xml.Name=="habits") LoadDetails(xml,now);
        foreach (var p in xml.Elements("point").Take(1344))
        {
            long ticks;int value;
            if (long.TryParse((string)p.Attribute("time"),out ticks) && ticks>=now.Date.AddDays(-55).Ticks &&
                ticks<=now.Ticks && int.TryParse(p.Value,out value)) Samples[new DateTime(ticks)]=Math.Max(0,Math.Min(100,value));
        }
    }
}

partial class Luma
{
    Habits habits=new Habits();
    string habitFile;
    int sample=-1;
    DateTime sampleDue,learnPause,adaptRetry;
    void LoadHabits()
    {
        string path=Path.Combine(Path.GetDirectoryName(configPath),"learning-"+MonitorTarget.Key(monitors.Id??"local")+".xml");
        if (path==habitFile) return;
        commandUndo=null;
        rejected=DateTime.MinValue;
        undoLevel=-1;
        habitFile=path; sample=-1;learnPause=adaptRetry=DateTime.MinValue;
        habits=new Habits();
        try { if (File.Exists(path)) habits.Load(Preferences.LoadXml(path),DateTime.Now); }
        catch (Exception) { LogEvent("Не удалось загрузить обучение"); }
    }
    void ManualSample(int value)
    {
        if (!preferences.Next.Learn || temporary!=null || queuedProfile!=null) return;
        sampleContext=ContextKey(false);sampleGroup=ContextKey(true);
        sample=value;
        sampleDue=DateTime.Now.AddSeconds(12-3*preferences.Smart.Sensitivity);
        learnPause=DateTime.Now.AddMinutes(45);
    }
    void SaveSample()
    {
        if (sample<0) return;
        try
        {
            if (!preferences.Next.Learn || habitFile==null) return;
            if(DateTime.Now<sampleDue || pending.ContainsKey(Panel.Brightness))return;
            habits.Add(DateTime.Now,sample);
            if(preferences.Smart.PerApp) habits.AddContext(sampleContext,sampleGroup,DateTime.Now,sample);
            WriteHabitFile();
        }
        catch (Exception) { LogEvent("Не удалось сохранить обучение"); }
        finally { sample=-1; }
    }
    void WriteHabitFile()
    {
            if(habitFile==null)return;
            Directory.CreateDirectory(Path.GetDirectoryName(habitFile));
            habits.Xml().Save(habitFile+".tmp");
            if (File.Exists(habitFile)) File.Replace(habitFile+".tmp",habitFile,null);
            else File.Move(habitFile+".tmp",habitFile);
    }
    bool AdaptiveOn(DateTime now)
    {
        return preferences.Next.Adapt && !preferences.Plan.Enabled && habits.Days(now)>=RequiredDays && now>=rejected;
    }
    async void AdaptTick(DateTime now)
    {
        if (now>=sampleDue) SaveSample();
        if (ModeBusy() || temporary!=null || manualProfile!=null || now<learnPause || now<adaptRetry ||
            !ddc || !light.IsEnabled || !AdaptiveOn(now)) return;
        int delta=Suggestion(now)-(int)light.Value;
        if (delta==0) return;
        int value=(int)light.Value+Math.Sign(delta);
        busy=true;
        try
        {
            if (await WriteScheduled(value)<0) throw new IOException();
            if (!pending.ContainsKey(Panel.Brightness)) Apply(Panel.Brightness,value);
        }
        catch (Exception) { adaptRetry=now.AddMinutes(1);ScheduleReconnect(); }
        finally {busy=false;}
    }
    void DrawLearning()
    {
        var today=DateTime.Today;
        var week=today.AddDays(-Schedule.Weekday(today));
        var chart=Get<Canvas>("LearningGraph");
        chart.Children.Clear();
        for (int j=0;j<2;j++)
        {
            var day=week.AddDays(j*5);
            var line=new Polyline { Stroke=Paint(j==0?"#FFCB6D":"#AFC4FF"),StrokeThickness=2.5 };
            for (int k=0;k<=96;k++)
            {
                int level=habits.Level(day.AddMinutes(15*(k%96)));
                if (level>=0) line.Points.Add(new Point(8+k*3.75,111-level));
            }
            chart.Children.Add(line);
        }
        Get<TextBlock>("LearnInfo").Text="Будни · "+habits.Days(week)+" дн.     Выходные · "+habits.Days(week.AddDays(5))+" дн.\n"+
            (habits.Days(today)<RequiredDays?"Нужно дней наблюдений этого типа · "+RequiredDays:
            "Сейчас подходит "+habits.Level(DateTime.Now)+"%. "+(preferences.Plan.Enabled?"У расписания приоритет.":"Можно включить адаптацию."));
    }
    void ClearLearning()
    {
        if (MessageBox.Show(settings,"Удалить данные обучения этого экрана?","Luma",MessageBoxButton.YesNo,
            MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
        try
        {
            if (habitFile!=null) {File.Delete(habitFile);File.Delete(habitFile+".tmp");}
            sample=-1;habits=new Habits();DrawLearning();DrawSuggestions();
        }
        catch (Exception) {Notice("Не удалось удалить данные обучения.");}
    }
}
