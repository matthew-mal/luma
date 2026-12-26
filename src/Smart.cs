using System;
using System.Linq;
using System.Xml.Linq;
using System.Windows.Controls;

sealed class Smart
{
    public bool AutoRate,Beta,PerApp,Warm,Popup=true,Title=true,ScaleText=true,Resources,Small;
    public int[] Hz={0,0,0,0};
    public int Delay=5, Min=30, Idle=5, Sensitivity=2, Kelvin=4500, Font=14, DockAlpha=70;
    public string Exclude="", Order="012", Favorites="Panel,Adapt,Versions",DockButtons="123";
    public string[] Presets={"Ночь","Обычно","День"};
    public void Global(Smart other)
    {
        Beta=other.Beta;Title=other.Title;Font=other.Font;Popup=other.Popup;Small=other.Small;
        DockAlpha=other.DockAlpha;DockButtons=other.DockButtons;Resources=other.Resources;Favorites=other.Favorites;
        ScaleText=other.ScaleText;
    }
    public XElement Xml()
    {
        return new XElement("smart",new XAttribute("rate",AutoRate),new XAttribute("beta",Beta),new XAttribute("apps",PerApp),
            new XAttribute("warm",Warm),new XAttribute("popup",Popup),new XAttribute("title",Title),new XAttribute("animate",ScaleText),
            new XAttribute("stats",Resources),new XAttribute("small",Small),new XAttribute("delay",Delay),new XAttribute("min",Min),
            new XAttribute("idle",Idle),new XAttribute("speed",Sensitivity),new XAttribute("kelvin",Kelvin),new XAttribute("font",Font),
            new XAttribute("alpha",DockAlpha),new XAttribute("exclude",Exclude),new XAttribute("order",Order),new XAttribute("favorites",Favorites),
            new XAttribute("buttons",DockButtons),Hz.Select(v=>new XElement("hz",v)),Presets.Select(t=>new XElement("label",t)));
    }
    public static Smart Read(XElement x)
    {
        var s=new Smart();
        if(x==null)return s;
        Func<string,bool> yes=n=>(string)x.Attribute(n)=="true";
        s.AutoRate=yes("rate");s.Beta=yes("beta");s.PerApp=yes("apps");s.Warm=yes("warm");
        s.Popup=yes("popup");s.Title=yes("title");s.ScaleText=yes("animate");s.Resources=yes("stats");s.Small=yes("small");
        s.Delay=Preferences.Number(x,"delay",2,60,5);s.Min=Preferences.Number(x,"min",5,600,30);
        s.Idle=Preferences.Number(x,"idle",1,120,5);s.Sensitivity=Preferences.Number(x,"speed",1,3,2);
        s.Kelvin=Preferences.Number(x,"kelvin",2700,6500,4500);s.Font=Preferences.Number(x,"font",12,18,14);
        s.DockAlpha=Preferences.Number(x,"alpha",30,100,70);
        s.Exclude=(string)x.Attribute("exclude")??"";
        var order=(string)x.Attribute("order")??"";
        if(string.Concat(order.OrderBy(c=>c))=="012")s.Order=order;
        s.Favorites=(string)x.Attribute("favorites")??"";
        s.DockButtons=(string)x.Attribute("buttons")??"123";
        int i=0;
        foreach(var hz in x.Elements("hz").Take(4))
        {
            int v;
            if(int.TryParse(hz.Value,out v) && v>=0 && v<=2000)s.Hz[i]=v;
            i++;
        }
        i=0;
        foreach(var title in x.Elements("label").Take(3))
        {
            if(title.Value.Trim()!="" && title.Value.Length<=10)s.Presets[i]=title.Value;
            i++;
        }
        return s;
    }
}

partial class Luma
{
    Smart smartDraft=new Smart();
    void Check(string id,bool value) { Get<CheckBox>(id).IsChecked=value; }
    void Put(string id,int value) { Get<Slider>(id).Value=value; }
    void LoadSmart(Smart s)
    {
        smartDraft=Smart.Read(s.Xml());
        Check("Policy",s.AutoRate);Check("Beta",s.Beta);Check("ByApp",s.PerApp);Check("SolarWarm",s.Warm);
        Check("TitlePercent",s.Title);Check("TweenText",s.ScaleText);Check("MeasurePc",s.Resources);
        Check("ExpandDock",s.Popup);Check("TinyDock",s.Small);
        Put("RateDelay",s.Delay);Put("RateMin",s.Min);Put("RateIdle",s.Idle);Put("Sensitivity",s.Sensitivity);
        Put("Kelvin",s.Kelvin);Put("FontLevel",s.Font);Put("DockAlpha",s.DockAlpha);
        for(int i=0;i<3;i++) { Get<TextBox>("PresetName"+i).Text=s.Presets[i];Check("DockOpt"+i,s.DockButtons.Contains((i+1).ToString())); }
        Get<TextBox>("SkipRate").Text=s.Exclude;
        RenderPriority();RenderRatePolicy();RenderFavorites();
    }

    bool ReadSmart(Preferences p)
    {
        var s=p.Smart=Smart.Read(smartDraft.Xml());
        s.AutoRate=Checked("Policy");s.Beta=Checked("Beta");s.PerApp=Checked("ByApp");s.Warm=Checked("SolarWarm");
        s.Title=Checked("TitlePercent");s.ScaleText=Checked("TweenText");s.Resources=Checked("MeasurePc");
        s.Popup=Checked("ExpandDock");s.Small=Checked("TinyDock");
        s.Delay=Value("RateDelay");s.Min=Value("RateMin");s.Idle=Value("RateIdle");s.Sensitivity=Value("Sensitivity");
        s.Kelvin=Value("Kelvin");s.Font=Value("FontLevel");s.DockAlpha=Value("DockAlpha");
        s.DockButtons="";
        for(int i=0;i<3;i++)
        {
            string label=Field("PresetName"+i);
            s.Presets[i]=label==""?presetNames[i]:label;
            if(Checked("DockOpt"+i))s.DockButtons+=(i+1).ToString();
        }
        try {s.Exclude=Comfort.Names(Field("SkipRate"));}
        catch(ArgumentException e){OpenTab("AutoHz");Notice(e.Message);return false;}
        if(s.Warm && p.Plan.Location==null){OpenTab("Schedule");Notice("Для тёплого оттенка после заката укажите город.");return false;}
        if(s.AutoRate && s.Hz.All(n=>n==0)){OpenTab("AutoHz");Notice("Выберите хотя бы одну частоту.");return false;}
        return true;
    }
}
