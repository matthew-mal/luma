using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;

sealed partial class Habits
{
    internal readonly Dictionary<int,int> Fixed=new Dictionary<int,int>();
    internal readonly Dictionary<string,Habits> Contexts=new Dictionary<string,Habits>();
    internal void AddContext(string app,string group,DateTime now,int value)
    {
        foreach(var key in new[]{app,group}.Distinct())
        {
            if(string.IsNullOrEmpty(key)) continue;
            if(!Contexts.ContainsKey(key))
            {
                if(Contexts.Count>=32) Contexts.Remove(Contexts.OrderBy(c=>c.Value.Samples.Keys.DefaultIfEmpty().Max()).First().Key);
                Contexts[key]=new Habits();
            }
            Contexts[key].Add(now,value);
        }
    }
    XElement Details()
    {
        return new XElement("details",Fixed.Select(p=>new XElement("override",new XAttribute("hour",p.Key),p.Value)),
            Contexts.Select(p=>new XElement("context",new XAttribute("key",p.Key),p.Value.Xml().Elements("point"))));
    }
    void LoadDetails(XElement root,DateTime now)
    {
        var xml=root.Element("details");
        if(xml==null)return;
        foreach(var x in xml.Elements("override").Take(48))
        {
            int k=Preferences.Number(x,"hour",0,47,-1),value;
            if(k>=0 && int.TryParse(x.Value,out value) && value>=0 && value<=100)Fixed[k]=value;
        }
        foreach(var x in xml.Elements("context").Take(32))
        {
            string key=(string)x.Attribute("key");
            if(string.IsNullOrEmpty(key)||key.Length>80)continue;
            var h=new Habits();h.Load(x,now);
            if(h.Samples.Count>0)Contexts[key]=h;
        }
    }
}

partial class Luma
{
    DateTime rejected;
    string sampleContext,sampleGroup;
    int RequiredDays { get {return new[]{5,3,2}[preferences.Smart.Sensitivity-1];} }
    string ContextKey(bool group)
    {
        if(string.IsNullOrWhiteSpace(lastWindow.Foreground) || lastWindow.OwnWindow)return "";
        if(!group)return MonitorTarget.Key(lastWindow.Foreground);
        int k=RateKind(preferences.Smart,preferences.Tools,lastWindow,0);
        return k==2?"video":k==1?"game":"work";
    }
    int Suggestion(DateTime now)
    {
        if(preferences.Smart.PerApp && !habits.Fixed.Keys.Any(k=>k/24==(Schedule.Weekday(now)>=5?1:0)))
            foreach(string k in new[]{ContextKey(false),ContextKey(true)})
            {
                Habits part;
                if(habits.Contexts.TryGetValue(k,out part) && part.Days(now)>=RequiredDays)return part.Level(now);
            }
        return habits.Level(now);
    }
    void SetupLearning()
    {
        On("AcceptLight",UseSuggestion);On("UseSuggestion",UseSuggestion);
        On("RejectLight",delegate{rejected=DateTime.Now.AddHours(1);DrawSuggestions();});
        On("SetPoint",()=>EditPoint(true));On("ResetPoint",()=>EditPoint(false));
    }
    void EditPoint(bool add)
    {
        int i=Value("EditHour")+(Checked("Weekends")?24:0);
        if(add)habits.Fixed[i]=Value("EditPoint");else habits.Fixed.Remove(i);
        try { WriteHabitFile(); Notice("Правка графика сохранена на этом ПК."); }
        catch(Exception){ Notice("Не удалось записать график."); }
        DrawLearning();DrawSuggestions();
    }
    void DrawSuggestions()
    {
        var now=DateTime.Now;
        int n=Suggestion(now);
        Get<TextBlock>("LearnProgress").Text="Дней этого типа · "+habits.Days(now)+" / "+RequiredDays+
            (preferences.Smart.PerApp?"    Контекстов · "+habits.Contexts.Count:"")+
            (n<0?"":now<rejected?"    Пропущено на час":"    Рекомендация · "+n+"%");
        Get<Button>("AcceptLight").IsEnabled=n>=0 && light.IsEnabled;
    }
    void UseSuggestion()
    {
        int level=Suggestion(DateTime.Now);
        if(level<0 || !light.IsEnabled || busy || trial!=0 || installing || closing || temporary!=null)
        { if(editing)Notice("Дождитесь подключения и завершите временный режим.");return; }
        rejected=DateTime.MinValue;
        Queue(Panel.Brightness,level);
    }
    void SuggestionTick(DateTime now)
    {
        var button=Get<Button>("UseSuggestion");
        int n=preferences.Next.Learn && now>=rejected && temporary==null ? Suggestion(now):-1;
        button.Visibility=n>=0 && n!=(int)light.Value?Visibility.Visible:Visibility.Collapsed;
        if(n>=0)button.Content="Рекомендуется "+n+"%   ·   Применить";
    }
}
