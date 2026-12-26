using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Controls;

partial class Luma
{
    sealed class Meter
    {
        public long Time;
        public int Cpu,Memory;
        public string Row() {return Time+" "+Cpu+" "+Memory;}
    }
    readonly List<Meter> metrics=new List<Meter>();
    DateTime nextMeter,previousTime;
    TimeSpan previousTicks;
    bool metricsDirty;
    void LoadResources()
    {
        try
        {
            string path=LocalFile("resources");
            if(!File.Exists(path))return;
            foreach(string line in File.ReadLines(path).Take(320))
            {
                var parts=line.Split(' ');
                var m=new Meter();
                if(parts.Length==3 && long.TryParse(parts[0],out m.Time) && m.Time>=DateTime.UtcNow.AddDays(-1).Ticks &&
                    m.Time<=DateTime.UtcNow.Ticks && int.TryParse(parts[1],out m.Cpu) && int.TryParse(parts[2],out m.Memory))
                    metrics.Add(m);
            }
        }
        catch(Exception) {LogEvent("Ошибка чтения показателей");}
    }
    void SaveResources()
    {
        if(!metricsDirty)return;
        try
        {
            Directory.CreateDirectory(StateFolder);
            File.WriteAllLines(LocalFile("resources"),metrics.Select(m=>m.Row()));
            metricsDirty=false;
        }
        catch(Exception) {LogEvent("Ошибка сохранения показателей");}
    }
    void ResourceTick(DateTime now)
    {
        if(!preferences.Smart.Resources || DateTime.UtcNow<nextMeter)return;
        var time=DateTime.UtcNow;
        nextMeter=time.AddMinutes(5);
        using(var proc=Process.GetCurrentProcess())
        {
            var cpu=proc.TotalProcessorTime;
            if(previousTime!=DateTime.MinValue && time>previousTime)
            {
                double load=(cpu-previousTicks).TotalSeconds*10000/(time-previousTime).TotalSeconds/Environment.ProcessorCount;
                metrics.Add(new Meter {Time=time.Ticks,Cpu=(int)Clamp(load,0,10000),Memory=(int)(proc.WorkingSet64/1048576)});
                metrics.RemoveAll(m=>m.Time<time.AddDays(-1).Ticks);
                metricsDirty=true;
                SaveResources();
            }
            previousTime=time;previousTicks=cpu;
        }
    }
    string DailyReport()
    {
        var day=metrics.Where(m=>m.Time>=DateTime.UtcNow.AddDays(-1).Ticks).ToList();
        return day.Count==0?"Пока нет данных. Первый замер через 5 минут.":
            "24 ч · "+day.Count+" замеров\nCPU · среднее "+(day.Average(m=>m.Cpu)/100).ToString("0.00")+
            "% · пик "+(day.Max(m=>m.Cpu)/100.0).ToString("0.00")+"%\nПамять · среднее "+day.Average(m=>m.Memory).ToString("0")+
            " МБ · пик "+day.Max(m=>m.Memory)+" МБ";
    }
    string DiagnosticText()
    {
        return "Luma "+Releases.Installed.ToString(3)+"\nDisplays: "+attached.Length+
            "\nDDC/CI: "+ddc+"\nSafe mode: "+safeMode+
            "\n"+(rates==null?"":rates.Resolution+" "+rates.Current+" Hz\nAvailable: "+string.Join(", ",rates.Options))+
            "\n"+DailyReport();
    }
    void SaveReport()
    {
        var dialog=new Microsoft.Win32.SaveFileDialog { Filter="TXT|*.txt",FileName="Luma-report.txt" };
        if(dialog.ShowDialog(settings)!=true)return;
        try {File.WriteAllText(dialog.FileName,DiagnosticText());Notice("Отчёт сохранён.");}
        catch(Exception){Notice("Не удалось сохранить отчёт.");}
    }
}
