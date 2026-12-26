using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

partial class Luma
{
    DateTime suspendedUntil;
    bool Suspended { get {return safeMode || suspendedUntil>DateTime.Now;} }
    AppObservation lastWindow=new AppObservation();
    static readonly string[] sources21={"Условия","Правила приложений","Кино и полный экран"};
    void SetupControl()
    {
        On("PauseAll",()=>PauseAll(60));
        On("Simulate",Simulate);
        SetupRates();
        SetupTemperature();
        SetupLearning();
        SetupTimers();
        SetupDock();
        SetupCustomize();
        On("SaveReport",SaveReport);
    }
    void RenderPriority()
    {
        var list=Get<StackPanel>("PriorityList");
        list.Children.Clear();
        foreach(char c in smartDraft.Order)
        {
            var id=c;
            int n=list.Children.Count;
            var button=Tile((n+1)+"   "+sources21[id-'0']+(n>0?"      ↑":"   ·   первое"),n==0,delegate {
                smartDraft.Order=id+smartDraft.Order.Replace(id.ToString(),"");
                RenderPriority();
            });
            button.ToolTip="Переместить на первое место";
            list.Children.Add(button);
        }
    }

    AppRule Decide(AppObservation state,DateTime now,bool rules)
    {
        var direct=rules?state.Match(preferences.Rules,activeRule,preferences.Extra.Exceptions):null;
        foreach(char c in preferences.Smart.Order)
        {
            AppRule found=c=='0'?AdvancedMatch(state,now):c=='1'?
                (direct!=null && direct.Trigger!=AppRule.AnyFull?direct:null):
                MatchSession(state,false)??(direct!=null && direct.Trigger==AppRule.AnyFull?direct:null);
            if(found!=null)return found;
        }
        return null;
    }

    async void PauseAll(int minutes)
    {
        if(safeMode){Notice("Выйдите из безопасного режима на вкладке «Состояние».");return;}
        if(busy || installing || trial!=0 || changingScreen || backgroundBusy) { if(editing)Notice("Дождитесь окончания операции.");return; }
        suspendedUntil=Suspended?DateTime.MinValue:DateTime.Now.AddMinutes(minutes);
        scheduleGeneration++;fade=null;lastTick=DateTime.MinValue;
        LogEvent(Suspended?"Пауза автоматики до "+suspendedUntil.ToString("HH:mm"):"Автоматика включена");
        if(Suspended)
        {
            if(beforeIdle>=0) { busy=true;try {await RestoreIdle();} catch(Exception){ScheduleReconnect();} finally{busy=false;} }
            if(activeRule!=null && !busy) await SwitchMode(null,null,false);
            RestorePolicy();
            DrawShades(DateTime.Now);
        }
        DrawCenter();
        RenderMode();
    }
    void DrawCenter()
    {
        var current=activeOverride??manualProfile;
        var back=temporary;
        string mode=Suspended?"Автоматика на паузе":current!=null?current.Name:Reason();
        Get<TextBlock>("NowState").Text=ScreenName+"  ·  "+Get<TextBlock>("LightValue").Text+
            (rates==null?"":"  ·  "+rates.Current+" Гц")+"\n"+mode+
            (current==null?"":"\n"+Reason())+
            (back==null?"":"\nРасписание и адаптация ждут возврата."+
            (back.Brightness<0?"":"\nИсходная яркость "+back.Brightness+"%")+(back.Hz==0?"":" · "+back.Hz+" Гц"))+
            (string.IsNullOrEmpty(rateMessage)?"":"\n"+rateMessage);
        Get<Button>("PauseAll").Content=Suspended?"Возобновить автоматику":"Приостановить на 1 час";
        Get<TextBlock>("Trace").Text=string.Join("\n",events.Reverse().Take(15));
    }
    void Simulate()
    {
        try
        {
            var time=DateTime.Today.AddMinutes(Schedule.Parse(Field("TestTime")));
            var app=lastWindow;
            var selected=Decide(app,time,preferences.Automatic);
            int level=preferences.Plan.Enabled?preferences.Plan.LevelAt(time):preferences.Next.Adapt?Suggestion(time):-1;
            var matches=preferences.Next.Conditions.Count(c=>c.Matches(app,time,attached.Length,BatteryPower,preferences.Plan.Location,lastUnlock));
            Get<TextBlock>("Forecast").Text=time.ToString("HH:mm")+"  ·  "+(app.Foreground??"Рабочий стол")+"\n"+
                (selected!=null?"Профиль «"+selected.Target.Name+"» · "+ModeDetails(selected.Target):level>=0?"Яркость "+level+"%":"Сохранить текущие настройки")+
                (matches>1?"\nСовпало правил · "+matches+". Действует верхнее.":"")+
                "\nБез учёта ручной паузы и таймеров.";
        }
        catch(ArgumentException e){Notice(e.Message);}
    }
    void ControlTick(DateTime now)
    {
        ResourceTick(now);
        TickTimers(now);
        if(editing && activeTab=="Center") DrawCenter();
        if(suspendedUntil!=DateTime.MinValue && now>=suspendedUntil)
        {suspendedUntil=DateTime.MinValue;lastTick=DateTime.MinValue;LogEvent("Автоматика возобновлена");RenderMode();}
        if(Suspended)return;
        if(!editing && (preferences.Smart.AutoRate || preferences.Smart.PerApp || preferences.Next.Conditions.Count>0))
        {
            try { var app=AppObservation.Read(false); if(!app.OwnWindow)lastWindow=app; }
            catch(Exception) {}
        }
        RateTick(now);
        TintTick(now);
        SuggestionTick(now);
    }
}
