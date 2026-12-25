using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

partial class Luma
{
    void RecordScene(Profile target)
    {
        if(!preferences.Tools.Stats) return;
        var now=DateTime.Now;
        var events=CurrentHour(now).Events;
        if(events.Count>=32) events.RemoveAt(0);
        events.Add(now.ToString("HH:mm")+"  "+(target==null?"Возврат":target.Name));
    }
    void DrawInsights(DateTime start)
    {
        var grid=Get<UniformGrid>("Heat");
        grid.Children.Clear();
        var rows=history.Where(p=>p.Key>=start && p.Key<DateTime.Today.AddDays(1)).OrderBy(p=>p.Key).ToList();
        var cells=rows.GroupBy(p=>Schedule.Weekday(p.Key)*24+p.Key.Hour).ToDictionary(g=>g.Key,g=>g.Sum(p=>p.Value.Seconds));
        int max=Math.Max(1,cells.Values.DefaultIfEmpty().Max());
        for(int i=0;i<168;i++)
        {
            int n;
            cells.TryGetValue(i,out n);
            var text=new[]{"Пн","Вт","Ср","Чт","Пт","Сб","Вс"}[i/24]+"  "+i%24+":00  ·  "+ElapsedLabel(n);
            var tile=new Border { Background=Paint(n>0?"#FFCB6D":"#454C5D"),Opacity=n==0?.45:.28+.72*n/max,
                CornerRadius=new CornerRadius(3),Margin=new Thickness(1),ToolTip=text,Cursor=Cursors.Hand };
            tile.MouseLeftButtonUp+=delegate {Get<TextBlock>("PointInfo").Text=text;};
            grid.Children.Add(tile);
        }
        var values=rows.Select(p=>p.Value).ToList();
        var hz=values.SelectMany(h=>h.Rates).GroupBy(p=>p.Key).OrderBy(g=>g.Key)
            .Select(g=>g.Key+" Гц · "+ElapsedLabel(g.Sum(x=>x.Value)));
        var last=rows.SelectMany(p=>p.Value.Events.Select(e=>p.Key.ToString("dd.MM")+"  "+e)).Reverse().Take(8);
        var week=DateTime.Today.AddDays(-6);
        int delta=history.Where(p=>p.Key>=week.AddDays(-7)).Sum(p=>(p.Key>=week?1:-1)*p.Value.Seconds);
        int skipped=values.Sum(h=>h.Skipped);
        var night=rows.Where(p=>p.Key.Hour<6 || p.Key.Hour>=22).Select(p=>p.Value).ToList();
        string tip=skipped>=3?"Часто откладываете отдых. Попробуйте увеличить рабочий интервал.":
            night.Sum(h=>h.Samples)>600 && night.Sum(h=>h.Total)>night.Sum(h=>h.Samples)*65?
            "По вечерам яркость выше 65%. Попробуйте ночную сцену.":
            values.Sum(h=>h.Seconds)>7200 && !preferences.Tools.Breaks?"Для длинных сеансов можно включить напоминания о перерывах.":"";
        Get<TextBlock>("Insight").Text=values.Count==0?"":string.Join("    ",hz)+"\nПерерывы · начато "+values.Sum(h=>h.Rested)+
            ", завершено "+values.Sum(h=>h.Finished)+", отложено "+skipped+
            "\n7 дней к предыдущим семи · "+(delta>=0?"+":"−")+ElapsedLabel(Math.Abs(delta))+
            (tip==""?"":"\n\n"+tip)+(last.Any()?"\n\nПоследние переключения\n"+string.Join("\n",last):"");
        if(values.Count==0) Get<TextBlock>("PointInfo").Text="";
    }

    string UsageCsv()
    {
        var start=DateTime.Today.AddDays(period==0?0:period==1?-6:-29);
        var csv=new StringBuilder("hour;active_seconds;mean_brightness;auto;breaks;completed;snoozed;hz_seconds;profiles_seconds;events\r\n");
        foreach(var p in history.Where(p=>p.Key>=start).OrderBy(p=>p.Key))
        {
            var h=p.Value;
            csv.AppendLine(string.Join(";",p.Key.ToString("yyyy-MM-dd HH:00"),h.Seconds.ToString(),
                h.Samples==0?"":Math.Round(h.Total/(double)h.Samples).ToString(),h.Changes.ToString(),
                h.Rested.ToString(),h.Finished.ToString(),h.Skipped.ToString(),
                CsvText(string.Join(" | ",h.Rates.Select(x=>x.Key+"="+x.Value))),
                CsvText(string.Join(" | ",h.Profiles.Select(x=>x.Key+"="+x.Value))),CsvText(string.Join(" | ",h.Events))));
        }
        return csv.ToString();
    }
    internal static string CsvText(string s)
    {
        return "\"'"+s.Replace("\"","\"\"").Replace("\n"," ").Replace("\r"," ")+"\"";
    }
    void ExportStats()
    {
        var dlg=new Microsoft.Win32.SaveFileDialog { Filter="CSV|*.csv",FileName="Luma-"+DateTime.Now.ToString("yyyy-MM-dd")+".csv" };
        if (dlg.ShowDialog(settings)!=true) return;
        try { File.WriteAllText(dlg.FileName,UsageCsv(),new UTF8Encoding(true));Notice("CSV сохранён."); }
        catch (Exception) {Notice("Ошибка записи CSV.");}
    }
}
