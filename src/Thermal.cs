using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;

partial class Luma
{
    DateTime nextTint;
    int appliedKelvin=-1;
    bool manualTint;
    string RgbFile { get {return Path.Combine(StateFolder,"rgb-"+MonitorTarget.Key(monitors.Id??"local")+".txt");} }
    static int[] TintValues(int[] baseline,int k)
    {
        if(k<2700 || k>6500 || baseline.Length!=3 || baseline.Any(v=>v<0 || v>100))throw new ArgumentException();
        double warm=(6500-k)/3800.0;
        return new[]{ baseline[0],(int)Math.Round(baseline[1]*(1-.34*warm)),(int)Math.Round(baseline[2]*(1-.72*warm)) };
    }
    void SetupTemperature()
    {
        int[] values={2700,3500,4500,5500,6500};
        var grid=Get<System.Windows.Controls.Primitives.UniformGrid>("TintPresets");
        foreach(int k in values)grid.Children.Add(Tile(k.ToString(),false,()=>Put("Kelvin",k)));
        On("ApplyTint",()=>ApplyTint(Value("Kelvin"),false,true));
        On("ClearTint",delegate {Check("SolarWarm",false);ApplyTint(6500,true,true);});
    }
    void ShowTint()
    {
        Get<TextBlock>("TintNote").Text=!ExtendedControls || color!=11?"Нужен подключённый MSI в режиме «Свой».":
            File.Exists(RgbFile)?"Исходный RGB сохранён для этого экрана.":"Перед изменением Luma сохранит исходный RGB.";
    }
    static void SetRgb(Panel panel,string path,int kelvin,bool reset,bool smooth)
    {
        if(Read(panel,Panel.ColorPreset)!=11)throw new IOException("Сначала выберите режим «Свой».");
        var codes=new byte[]{0x16,0x18,0x1a};
        var before=codes.Select(panel.ControlValue).ToArray();
        if(before.Any(v=>v<0 || v>100))throw new IOException("Не удалось прочитать RGB.");
        if(!File.Exists(path))
        {
            if(reset) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllLines(path,before.Select(v=>v.ToString()));
        }
        var original=File.ReadAllLines(path).Select(int.Parse).ToArray();
        int[] next=TintValues(original,kelvin),prev=(int[])before.Clone();
        int steps=smooth?5:1;
        try
        {
            for(int j=1;j<=steps;j++)
                for(int i=0;i<3;i++)
                {
                    int value=before[i]+(next[i]-before[i])*j/steps;
                    if(prev[i]!=value) {panel.SetControl(codes[i],value);prev[i]=value;}
                }
            if(reset)File.Delete(path);
        }
        catch
        {
            for(int i=0;i<3;i++)try {panel.SetControl(codes[i],before[i]);}catch(Exception){}
            throw;
        }
    }
    async void ApplyTint(int k,bool reset,bool user)
    {
        if(busy || installing || closing || trial!=0 || temporary!=null || selectedMonitor==null || !ExtendedControls ||
            color!=11 || changingScreen || pending.Count>0 || k<2700 || k>6500)
        { if(editing)Notice("Завершите сцену и включите цвет «Свой» на MSI.");return; }
        busy=true;
        var target=selectedMonitor;string file=RgbFile;
        try
        {
            await Task.Run(()=>{using(var panel=new Panel(target)) SetRgb(panel,file,k,reset,user);});
            appliedKelvin=k;
            manualTint=user;
            LogEvent(reset?"RGB восстановлен":"Оттенок ≈ "+k+" K");
            if(editing) {ShowTint();Notice(reset?"Исходный RGB восстановлен.":"Применено ≈ "+k+" K");}
        }
        catch(Exception e)
        {
            nextTint=DateTime.Now.AddMinutes(10);
            LogEvent("Не удалось применить оттенок");
            if(editing) Notice(e.Message);
        }
        finally {busy=false;}
    }
    internal static int SolarTint(int target,int minute,int rise,int set)
    {
        double f=minute<rise?1:minute<set?Math.Max(0,1-(minute-rise)/30.0):Math.Min(1,(minute-set)/30.0);
        return (int)Math.Round(6500+(target-6500)*f);
    }
    void TintTick(DateTime now)
    {
        if(!preferences.Smart.Warm || preferences.Plan.Location==null || now<nextTint || manualTint ||
            ModeBusy() || !ExtendedControls || color!=11 || temporary!=null)return;
        nextTint=now.AddMinutes(1);
        var sun=preferences.Plan.Location;
        int? rise=sun.Minute(now.Date,1),set=sun.Minute(now.Date,2);
        if(!rise.HasValue || !set.HasValue)return;
        int k=SolarTint(preferences.Smart.Kelvin,now.Hour*60+now.Minute,rise.Value,set.Value);
        if(k==appliedKelvin || k==6500 && !File.Exists(RgbFile))return;
        ApplyTint(k,k==6500,false);
    }
}
