using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Controls;
using Forms = System.Windows.Forms;

sealed class Condition
{
    public readonly AppRule Rule = new AppRule { Trigger=AppRule.Active };
    public bool Full, Multi, Battery, Dusk, Unlocked;
    public int Start,End;
    public bool Matches(AppObservation app,DateTime now,int screens,bool battery,Sun location,DateTime unlocked)
    {
        if (Full && !app.Fullscreen || Multi && screens<2 || Battery && !battery ||
            Unlocked && (now<unlocked || (now-unlocked).TotalMinutes>=5) ||
            Rule.App!="" && !string.Equals(Rule.App,app.Foreground,StringComparison.OrdinalIgnoreCase)) return false;
        int n=now.Hour*60+now.Minute;
        if (Dusk)
        {
            if (location==null) return false;
            var set=location.Minute(now.Date,2);
            var rise=location.Minute(now.Date,1);
            if (!set.HasValue || !rise.HasValue || n>=rise.Value && n<set.Value) return false;
        }
        return Start==End || (Start<End ? n>=Start && n<End : n>=Start || n<End);
    }
    public string Summary()
    {
        var parts=new List<string>();
        if (Rule.App!="") parts.Add(Rule.App);
        if (Full) parts.Add("весь экран");
        if (Multi) parts.Add("2+ экрана");
        if (Battery) parts.Add("батарея");
        if (Dusk) parts.Add("после заката");
        if (Unlocked) parts.Add("после разблокировки");
        if (Start!=End) parts.Add(Schedule.Format(Start)+"–"+Schedule.Format(End));
        return string.Join(" · ",parts);
    }
    public XElement Xml()
    {
        return new XElement("if", new XAttribute("app",Rule.App),new XAttribute("profile",Rule.Target.Name),
            new XAttribute("start",Start),new XAttribute("end",End),new XAttribute("full",Full),
            new XAttribute("multi",Multi),new XAttribute("battery",Battery),new XAttribute("dusk",Dusk),new XAttribute("unlock",Unlocked));
    }
    public static Condition Read(XElement x,List<Profile> profiles)
    {
        var c=new Condition { Start=Preferences.Number(x,"start",0,1439,0),End=Preferences.Number(x,"end",0,1439,0),
            Full=(string)x.Attribute("full")=="true",Multi=(string)x.Attribute("multi")=="true",
            Battery=(string)x.Attribute("battery")=="true",Dusk=(string)x.Attribute("dusk")=="true",
            Unlocked=(string)x.Attribute("unlock")=="true" };
        c.Rule.App=(string)x.Attribute("app")??"";
        c.Rule.Target=profiles.Find(p=>p.Name==(string)x.Attribute("profile"));
        return c.Rule.Target==null || c.Rule.App.Length>120 || c.Summary()=="" ? null:c;
    }
}

partial class Luma
{
    DateTime lastUnlock;
    List<Condition> conditions=new List<Condition>();
    Profile conditionTarget;
    void OnSession(object sender, Microsoft.Win32.SessionSwitchEventArgs e)
    {
        if (e.Reason==Microsoft.Win32.SessionSwitchReason.SessionUnlock)
            win.Dispatcher.BeginInvoke(new Action(delegate {lastUnlock=DateTime.Now; ScheduleReconnect();}));
    }
    static bool BatteryPower { get { return Forms.SystemInformation.PowerStatus.PowerLineStatus==Forms.PowerLineStatus.Offline; } }
    AppRule AdvancedMatch(AppObservation app, DateTime now)
    {
        foreach (var c in preferences.Next.Conditions)
        {
            if (app.OwnWindow && c.Rule==activeRule && (c.Rule.App!="" || c.Full)) return activeRule;
            if (c.Matches(app,now,attached.Length,BatteryPower,preferences.Plan.Location,lastUnlock)) return c.Rule;
        }
        return null;
    }
    void SetupConditions()
    {
        On("ConditionAdd",()=>CheckCondition(true));
        On("ConditionTest",()=>CheckCondition(false));
        On("ConditionPick",delegate
        {
            var box=Get<TextBox>("ConditionApp");
            Processes(box,name=>box.Text=name+".exe");
        });
    }
    void CheckCondition(bool save)
    {
        try
        {
            var c=new Condition { Full=Checked("NeedFull"),Battery=Checked("NeedBattery"),Multi=Checked("NeedMulti"),
                Dusk=Checked("NeedDusk"),Unlocked=Checked("NeedUnlock"),
                Start=Schedule.Parse(Field("NeedFrom")), End=Schedule.Parse(Field("NeedTo")) };
            c.Rule.App=Field("ConditionApp")==""?"":AppRule.Normalize(Field("ConditionApp"));
            c.Rule.Target=conditionTarget;
            if (c.Summary()=="") throw new ArgumentException("Выберите хотя бы одно условие.");
            if (!drafts.Contains(conditionTarget)) throw new ArgumentException("Сначала создайте профиль или сцену.");
            var location=ReadScheduleEditor().Location;
            if (c.Dusk && location==null) throw new ArgumentException("Укажите город на вкладке «Расписание».");
            if (conditions.Any(item=>item.Summary().Equals(c.Summary(),StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("Такие условия уже есть. Удалите прежнее правило для замены.");
            if (!save)
            {
                var app=new AppObservation { Fullscreen=c.Full, Foreground=c.Rule.App };
                Notice(c.Matches(app,DateTime.Now,attached.Length,BatteryPower,location,lastUnlock)?
                    "При выбранном окне сейчас сработает «"+conditionTarget.Name+"».":"Другие условия сейчас не выполнены.");
                return;
            }
            bool overlap=conditions.Any(item=>item.Rule.Target!=c.Rule.Target &&
                (item.Rule.App=="" || c.Rule.App=="" || item.Rule.App.Equals(c.Rule.App,StringComparison.OrdinalIgnoreCase)) &&
                Enumerable.Range(0,1440).Any(m=>Overlaps(item,m) && Overlaps(c,m)));
            if (conditions.Count>=24) throw new ArgumentException("Можно создать до 24 правил.");
            conditions.Add(c);
            RenderConditions();
            Notice(overlap?"Возможен конфликт. При совпадении действует верхнее правило.":"Правило добавлено. Сохраните настройки.");
        }
        catch (ArgumentException e) { Notice(e.Message); }
    }
    static bool Overlaps(Condition c,int m)
    {
        return c.Start==c.End || (c.Start<c.End ? m>=c.Start && m<c.End : m>=c.Start || m<c.End);
    }
    void RenderConditions()
    {
        conditions.RemoveAll(c=>!drafts.Contains(c.Rule.Target));
        if (!drafts.Contains(conditionTarget)) conditionTarget=drafts.FirstOrDefault();
        var actions=Get<System.Windows.Controls.Primitives.UniformGrid>("Targets");
        actions.Children.Clear();
        foreach (var profile in drafts) actions.Children.Add(Tile(profile.Name,profile==conditionTarget,delegate {
            conditionTarget=profile;RenderConditions(); }));
        var list=Get<StackPanel>("Conditions");
        list.Children.Clear();
        foreach (var c in conditions)
        {
            int index=conditions.IndexOf(c);
            var row=new DockPanel();
            var remove=Tile("×",false,delegate { conditions.Remove(c);RenderConditions(); });
            var up=Tile("↑",false,delegate { conditions.Remove(c);conditions.Insert(index-1,c);RenderConditions(); });
            up.IsEnabled=index>0;
            foreach (var b in new[]{remove,up}) { b.Width=36;DockPanel.SetDock(b,Dock.Right);row.Children.Add(b); }
            row.Children.Add(new TextBlock { Text=(index+1)+". "+c.Summary()+" → "+c.Rule.Target.Name,
                TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center });
            list.Children.Add(row);
        }
    }
}
