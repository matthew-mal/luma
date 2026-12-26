using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

partial class Luma
{
    static readonly string[] rateNames={"Рабочий стол","Игры и полный экран","Видео на весь экран","Бездействие"};
    Rates rateBase;
    int rateCandidate=-1,rateApplied;
    DateTime rateSince,rateAfter;
    string rateMessage="",lockedScreen;
    bool LockedRate {get{return lockedScreen!=null && lockedScreen==monitors.Id;}}
    void SetupRates()
    {
        On("LockHz",delegate
        {
            if(rates==null || changingMode || busy || activeOverride!=null || trial!=0)
            { Notice("Сначала завершите активную сцену и проверьте частоту.");return; }
            lockedScreen=LockedRate?null:monitors.Id;
            if(!LockedRate) rateCandidate=-1;
            RenderRatePolicy();
        });
    }
    void RenderRatePolicy()
    {
        var list=Get<StackPanel>("HzModes");
        list.Children.Clear();
        for(int i=0;i<4;i++)
        {
            int k=i;
            list.Children.Add(new TextBlock{Text=rateNames[i],Margin=new Thickness(2,7,2,2)});
            var choices=new UniformGrid{Columns=4};
            var values=new[]{0,smartDraft.Hz[k]}.Concat(rates==null?new int[0]:rates.Options.ToArray()).Distinct().OrderBy(v=>v);
            foreach(int n in values)
            {
                bool ok=n==0 || rates!=null && rates.Options.Contains(n) && Approved(rates.Resolution,n);
                choices.Children.Add(Tile(n==0?"Исходная":n+" Гц"+(ok?"":" *"),n==smartDraft.Hz[k],delegate {
                    smartDraft.Hz[k]=n;RenderRatePolicy(); }));
            }
            list.Children.Add(choices);
        }
        Get<Button>("LockHz").Content=LockedRate?"Снять фиксацию частоты":"Зафиксировать текущую до выхода";
        Get<TextBlock>("RateStatus").Text=LockedRate?"Зафиксировано · "+(rates==null?"—":rates.Current+" Гц"):rateMessage;
    }
    static int RateKind(Smart s,Studio video,AppObservation a,uint idle)
    {
        if(Comfort.Contains(s.Exclude,a.Foreground))return -1;
        if(a.Fullscreen && (Comfort.Contains(video.Players,a.Foreground) ||
            video.Browsers && Comfort.Contains(video.BrowserList,a.Foreground))) return 2;
        if(a.Game(s.Exclude))return 1;
        return idle>=60*s.Idle?3:0;
    }
    void RestorePolicy()
    {
        if(rateBase==null)return;
        try
        {
            if(rateBase.Matches(rateApplied) && !rateBase.Restore())
                throw new InvalidOperationException();
            rateMessage="Авточастота · возврат";
            ScheduleReconnect();
        }
        catch(Exception){rateMessage="Проверьте частоту после восстановления";ScheduleReconnect();}
        rateBase=null;rateApplied=0;rateCandidate=-1;
        LogEvent(rateMessage);
    }
    bool SceneControlsRate
    {
        get { return temporary!=null && (activeRule==null || activeOverride==null || activeOverride.Hz!=0); }
    }
    void RateTick(DateTime now)
    {
        var s=preferences.Smart;
        if(busy || editing || closing || installing || trial!=0 || changingScreen || backgroundBusy ||
            pending.Count!=0 || brightnessDelta!=0 || rates==null || LockedRate || SceneControlsRate) return;
        if(!s.AutoRate){RestorePolicy();return;}
        if(rateBase!=null && rates.Current!=rateApplied)
        {
            rateBase=null;rateApplied=0;rateCandidate=-1;rateAfter=now.AddSeconds(s.Min);
            return;
        }
        int kind=RateKind(s,preferences.Tools,lastWindow,InactiveSeconds());
        int target=kind<0?0:s.Hz[kind];
        if(rateCandidate!=target){rateCandidate=target;rateSince=now;return;}
        if((now-rateSince).TotalSeconds<s.Delay || now<rateAfter)return;
        if(target==0)
        {
            if(rateBase!=null){RestorePolicy();rateAfter=now.AddSeconds(s.Min);}
            return;
        }
        if(target==rates.Current)return;
        try
        {
            if(!rates.Options.Contains(target) || !Approved(rates.Resolution,target))
            {
                rateMessage="Сначала подтвердите "+target+" Гц вручную.";
                rateAfter=now.AddSeconds(s.Min);return;
            }
            var previous=rates;
            if(!previous.Matches(previous.Current)){ ScheduleReconnect();return; }
            previous.TryRate(target);
            if(!previous.Matches(target))
            {
                previous.Restore();
                throw new InvalidOperationException();
            }
            if(rateBase==null)rateBase=previous;
            rateApplied=target;
            rateMessage=rateNames[kind]+" → "+target+" Гц";
            rateAfter=now.AddSeconds(s.Min);
            LogEvent(rateMessage);
            Refresh();
        }
        catch(Exception){rateMessage="Windows отклонила смену частоты";rateAfter=now.AddMinutes(1);ScheduleReconnect();}
    }
}
