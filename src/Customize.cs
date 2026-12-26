using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

partial class Luma
{
    static readonly string[] glyphs={"","☀","☾","♫","★","◆"};
    static readonly string[] tints={"","#FFCB6D","#AFC4FF","#72DBB8","#FFB5A5"};
    int confirmedLevel=-1,undoLevel=-1,undoColor,undoLanguage=-1,undoHz;
    DateTime lastManual;
    bool undoing;
    int displayTarget,displayLevel=-1;
    readonly DispatcherTimer digits=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(20)};
    void SetupCustomize()
    {
        On("CloneScene",delegate
        {
            if(draft==null || drafts.Count>=Profile.Limit){Notice("Выберите профиль. Максимум восемь.");return;}
            var clone=draft.Copy();clone.Key=0;
            int n=2;string name=clone.Name.Substring(0,Math.Min(16,clone.Name.Length));
            do {clone.Name=name+" "+n++;}while(drafts.Any(p=>p.Name==clone.Name));
            drafts.Add(clone);EditProfile(clone);
        });
        On("ShiftScene",delegate {if(draft!=null)MoveProfile(draft,drafts.IndexOf(draft)-1);});
        win.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Z && Keyboard.Modifiers==ModifierKeys.Control && !editing){UndoManual();e.Handled=true;}};
        digits.Tick+=delegate
        {
            int diff=displayTarget-displayLevel;
            displayLevel+=Math.Sign(diff)*Math.Max(1,(int)Math.Ceiling(Math.Abs(diff)*.42));
            Get<TextBlock>("LightValue").Text=displayLevel+"%";
            if(displayLevel==displayTarget)digits.Stop();
        };
        Get<Slider>("FontLevel").ValueChanged+=delegate{if(editing && !filling)PreviewLook();};
    }
    void DisplayPercent(int value)
    {
        bool animate=preferences.Smart.ScaleText && CurrentLook.Animate && win.IsVisible && !editing && displayLevel>=0;
        digits.Stop();displayTarget=value;
        if(animate && Math.Abs(value-displayLevel)>2)
        {
            Get<TextBlock>("LightValue").Text=displayLevel+"%";
            digits.Start();
        }
        else {displayLevel=value;Get<TextBlock>("LightValue").Text=value+"%";}
        UpdatePercentTitle();
    }
    void UpdatePercentTitle()
    {
        string suffix=preferences.Smart.Title && light.IsEnabled && displayTarget>=0?" · "+displayTarget+"%":"";
        Get<TextBlock>("ScreenTitle").Text=(suffix==""?"":displayTarget+"% · ")+ScreenName;
        win.Title="Luma · "+ScreenName+suffix;
    }
    void RememberManual(byte id)
    {
        if(undoing || selectedMonitor==null)return;
        if(id==Panel.Brightness && undoLevel>=0 && DateTime.Now-lastManual<TimeSpan.FromSeconds(1))
        {lastManual=DateTime.Now;return;}
        undoLevel=id==Panel.Brightness?confirmedLevel:-1;
        undoColor=id==Panel.ColorPreset && colors.ContainsKey(color)?color:0;
        undoLanguage=id==Panel.OsdLanguage?language:-1;
        undoHz=0;lastManual=DateTime.Now;
    }
    void UndoManual()
    {
        if(ModeBusy())return;
        if(temporary!=null){DismissRule();return;}
        undoing=true;
        try
        {
            if(undoLevel>=0)Queue(Panel.Brightness,undoLevel);
            if(undoColor>0)Queue(Panel.ColorPreset,undoColor);
            if(undoLanguage>=0)Queue(Panel.OsdLanguage,undoLanguage);
            if(undoHz>0 && rates!=null && rates.Options.Contains(undoHz)) BeginRate(undoHz);
            undoLevel=undoLanguage=-1;undoColor=undoHz=0;
        }
        finally {undoing=false;}
    }
    void RenderSymbols()
    {
        Choices("SceneIcons",new[]{"Нет","☀","☾","♫","★","◆"},draft.Glyph,n=>{draft.Glyph=n;ProfileChoices();RenderSymbols();});
        Choices("SceneColors",new[]{"Тема","Мёд","Небо","Мята","Роза"},draft.Tint,n=>{draft.Tint=n;ProfileChoices();RenderSymbols();});
    }
    Button ProfileTile(Profile p,bool selected,Action action)
    {
        var b=Tile((p.Glyph==0?"":glyphs[p.Glyph]+"  ")+p.Name,selected,action);
        if(p.Tint!=0)
        {
            var c=ColorOf(tints[p.Tint]);
            b.Background=new SolidColorBrush(c);b.Foreground=new SolidColorBrush(Ink(c));
            if(selected){b.BorderThickness=new Thickness(2);b.BorderBrush=Paint("#F6F7FC");}
        }
        return b;
    }
    void MoveProfile(Profile item,int index)
    {
        if(index<0 || index>=drafts.Count || !drafts.Remove(item))return;
        drafts.Insert(index,item);
        EditProfile(item);
    }
    Button DragProfile(Profile p)
    {
        var b=ProfileTile(p,p==draft,()=>EditProfile(p));
        b.AllowDrop=true;
        Point start=new Point();
        b.PreviewMouseLeftButtonDown+=(s,e)=>start=e.GetPosition(b);
        b.PreviewMouseMove+=(s,e)=>
        {
            if(e.LeftButton==MouseButtonState.Pressed && b.IsMouseCaptured && (e.GetPosition(b)-start).Length>7)
            {
                b.ReleaseMouseCapture();
                DragDrop.DoDragDrop(b,new DataObject("Luma.Profile",drafts.IndexOf(p).ToString()),DragDropEffects.Move);
            }
        };
        b.Drop+=(s,e)=>{
            int index;
            if(int.TryParse(e.Data.GetData("Luma.Profile",false) as string,out index) && index>=0 && index<drafts.Count)
                MoveProfile(drafts[index],drafts.IndexOf(p));
        };
        return b;
    }
}
