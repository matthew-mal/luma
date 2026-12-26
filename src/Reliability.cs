using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Windows.Controls;

partial class Luma
{
    bool safeMode,bootTracked;
    DateTime healthyAfter,healthAt,measured;
    TimeSpan previousCpu;
    string StateFolder { get {return Path.GetDirectoryName(configPath);} }
    string BootMarker {get {return Path.Combine(StateFolder,"startup-2.count");}}
    string BeforeTwo {get {return Path.Combine(StateFolder,"before-2.0");}}
    void PrepareBoot(bool requested)
    {
        safeMode=requested;
        try
        {
            Directory.CreateDirectory(StateFolder);
            int n=0;
            if(File.Exists(BootMarker)) int.TryParse(File.ReadAllText(BootMarker),out n);
            safeMode|=n>=3;
            File.WriteAllText(BootMarker,Math.Min(3,n+1).ToString());
            bootTracked=true;
            healthyAfter=DateTime.Now.AddSeconds(60);
        }
        catch(Exception) {LogEvent("Не удалось записать состояние запуска");}
        if(!File.Exists(configPath) || Directory.Exists(BeforeTwo)) return;
        try
        {
            var temp=BeforeTwo+"-"+Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(temp);
            foreach(var path in Directory.GetFiles(StateFolder))
            {
                string name=Path.GetFileName(path);
                if ((name.StartsWith("settings.") || name.StartsWith("confirmed-") ||
                    new[]{"versions.txt","skip.txt","activity.xml"}.Contains(name)) &&
                    (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0)
                    File.Copy(path,Path.Combine(temp,name));
            }
            Directory.Move(temp,BeforeTwo);
        }
        catch(Exception) { LogEvent("Не удалось создать полную копию перед 2.0"); }
    }
    void ClearBoot()
    {
        if(!bootTracked) return;
        try { File.Delete(BootMarker);bootTracked=false; }
        catch(Exception) {}
    }
    void ResumeNormal()
    {
        safeMode=false;
        ClearBoot();
        RestartSchedule();
        RefreshStudio();
        ShowHealth();
    }
    void WatchHealth(DateTime now)
    {
        if (bootTracked && now>=healthyAfter) ClearBoot();
        if (editing && activeTab=="System" && now>=healthAt) ShowHealth();
    }
    void ShowHealth()
    {
        var now=DateTime.UtcNow;
        healthAt=DateTime.Now.AddSeconds(2);
        using (var proc=Process.GetCurrentProcess())
        {
            var cpu=proc.TotalProcessorTime;
            double seconds=(now-measured).TotalSeconds;
            string load=measured==DateTime.MinValue || seconds<.1 ? "измерение…" :
                Math.Max(0,(cpu-previousCpu).TotalSeconds*100/seconds/Environment.ProcessorCount).ToString("0.00")+"%";
            Get<TextBlock>("Vitals").Text="Память · "+proc.WorkingSet64/1048576+" МБ     CPU · "+load+
                "\nПодключено экранов · "+attached.Length+"     DDC/CI · "+(ddc?"есть ответ":"нет ответа");
            previousCpu=cpu;measured=now;
        }
        Get<TextBlock>("DayReport").Text=DailyReport();
        Get<TextBlock>("BootState").Text=safeMode?"Безопасный режим · автоматизация отключена":"Обычный режим";
        ShowSection("ResumeNormal",safeMode);
        Get<TextBlock>("ArchiveState").Text=File.Exists(Path.Combine(BeforeTwo,"settings.xml"))?
            @"Копия до перехода на 2.0 · %LOCALAPPDATA%\Luma\before-2.0":"Копии до 2.0 нет. Доступные копии см. в разделе «Копии и импорт».";
    }
}
