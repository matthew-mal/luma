using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

partial class Luma
{
    sealed class Alarm
    {
        public string Screen,Name;
        public DateTime At;
        public int Kind,Level;
        public string Summary { get { return At.ToString("HH:mm")+"   "+alarmNames[Kind]+(Kind==1?" "+Level+"%":"")+" · "+Name; } }
    }
    static readonly string[] alarmNames={"Выключить монитор","Яркость","Завершить сцену","Ночной режим","Вернуть автоматику","Перерыв"};
    readonly List<Alarm> alarms=new List<Alarm>();
    int alarmKind;
    bool alarmActive;
    static DateTime AlarmTime(string text,DateTime now)
    {
        int minutes;
        if(int.TryParse(text,out minutes) && minutes>=1 && minutes<=1440)return now.AddMinutes(minutes);
        var time=now.Date.AddMinutes(Schedule.Parse(text));
        return time<=now?time.AddDays(1):time;
    }
    void SetupTimers()
    {
        Put("TimedLevel",10);
        SelectAlarm(0);
        On("AddAlarm",delegate {
            try
            {
                if(!ScheduleAlarm(alarmKind,AlarmTime(Field("AlarmTime"),DateTime.Now),Value("TimedLevel")))
                    Notice("Проверьте выбранный монитор. Доступно до 12 таймеров, питание только для MSI.");
            }
            catch(ArgumentException) {Notice("Минуты от 1 до 1440 или время ЧЧ:ММ.");}
        });
    }
    void SelectAlarm(int k) {alarmKind=k;Choices("TimerTypes",alarmNames,k,SelectAlarm);}
    bool ScheduleAlarm(int k,DateTime at,int value)
    {
        if(selectedMonitor==null || alarms.Count>=12 || k==0 && !ExtendedControls)return false;
        alarms.Add(new Alarm {Name=ScreenName,Screen=monitors.Id,Kind=k,At=at,Level=value});
        DrawTimers();return true;
    }
    void DrawTimers()
    {
        var list=Get<StackPanel>("AlarmList");list.Children.Clear();
        foreach(var a in alarms.OrderBy(x=>x.At))
        {
            var row=new DockPanel();
            var remove=Tile("×",false,delegate{alarms.Remove(a);DrawTimers();});
            remove.Width=34;
            var later=Tile("+10 мин",false,delegate{a.At=a.At.AddMinutes(10);DrawTimers();});
            later.Width=80;
            foreach(var b in new[]{remove,later}){DockPanel.SetDock(b,Dock.Right);row.Children.Add(b);}
            row.Children.Add(new TextBlock{ Text=a.Summary,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap });
            list.Children.Add(row);
        }
        if(alarms.Count==0)list.Children.Add(new TextBlock{Text="Нет запущенных таймеров."});
    }
    async void TickTimers(DateTime now)
    {
        var first=alarms.OrderBy(a=>a.At).FirstOrDefault();
        var label=Get<Button>("NextTimer");
        label.Visibility=first==null?Visibility.Collapsed:Visibility.Visible;
        var hint=Get<TextBlock>("AlarmCountdown");
        if(first==null || alarmActive){hint.Text="";return;}
        label.Content=alarmNames[first.Kind]+"  ·  "+TimeSpan.FromSeconds(Math.Max(0,(int)(first.At-now).TotalSeconds)).ToString(@"hh\:mm\:ss");
        bool mode=first.Kind==2 || first.Kind==3;
        hint.Text=mode && first.At<=now && editing ? "Закройте настройки, чтобы сменить режим. Через 5 минут таймер будет пропущен." : label.Content.ToString();
        if(first.At>now || busy || changingScreen || installing || closing || trial!=0 || pending.Count!=0 || safeMode || backgroundBusy)return;
        if(mode && ModeBusy() && (now-first.At).TotalMinutes<=5)return;
        alarms.Remove(first);DrawTimers();
        if(first.Screen!=monitors.Id || (now-first.At).TotalMinutes>5)
        {LogEvent("Таймер пропущен · экран изменился или время истекло");return;}
        alarmActive=true;
        try
        {
            switch(first.Kind)
            {
                case 0:
                    if(!ExtendedControls || selectedMonitor==null)break;
                    if(MessageBox.Show("Выключить "+ScreenName+" по таймеру? Для включения может потребоваться кнопка монитора.",
                        "Luma",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)break;
                    if(busy || changingScreen || closing || installing || first.Screen!=monitors.Id || trial!=0)break;
                    busy=true;
                    var screen=selectedMonitor;
                    try { await Task.Run(()=>{using(var panel=new Panel(screen))panel.SetControl(0xd6,5);}); }
                    finally {busy=false;}
                    break;
                case 1:Queue(Panel.Brightness,first.Level);break;
                case 2:if(temporary!=null)DismissRule();break;
                case 3:if(!nightOn)ChangeTemporary(null,true);break;
                case 4:if(Suspended)PauseAll(0);RestartSchedule();learnPause=DateTime.MinValue;break;
                case 5:ShowBreak(false);break;
            }
        }
        catch(Exception){LogEvent("Ошибка таймера · "+alarmNames[first.Kind]);}
        finally{alarmActive=false;}
    }
}
