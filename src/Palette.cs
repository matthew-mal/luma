using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

sealed class Quick
{
    internal string Kind;
    internal int Value;
    public static Quick Parse(string raw,List<Profile> profiles)
    {
        string s=raw.Trim().ToLowerInvariant().Replace('ё','е');
        if (s.Length==0 || s.Length>70) return null;
        if (s=="вернуть" || s=="undo" || s=="restore") return new Quick {Kind="undo"};
        var rate=Regex.Match(s,@"^([0-9]{2,4})\s*(гц|hz)$");
        if (rate.Success) return new Quick { Kind="hz",Value=int.Parse(rate.Groups[1].Value) };
        var num=Regex.Match(s,@"^([+-]?)([0-9]{1,3})%?$");
        if (num.Success)
        {
            int v=int.Parse(num.Groups[2].Value);
            if (v>100) return null;
            return new Quick { Kind=num.Groups[1].Length==0?"level":"step",Value=num.Groups[1].Value=="-"?-v:v };
        }
        int minutes=0;
        var span=Regex.Match(s,@"^(.+?)\s+([0-9]{1,4})\s*(ч|h|м|m|min)$");
        if (span.Success)
        {
            minutes=int.Parse(span.Groups[2].Value)*("чh".Contains(span.Groups[3].Value)?60:1);
            if (minutes==0 || minutes>1440) return null;
            s=span.Groups[1].Value;
        }
        if (s=="pause" || s=="пауза") return new Quick { Kind="pause",Value=minutes==0?30:minutes };
        int i=profiles.FindIndex(p=>p.Name.ToLowerInvariant().Replace('ё','е')==s);
        if (i>=0) return new Quick {Kind="profile"+i,Value=minutes};
        if (s=="ночь" || s=="night" || s=="кино" || s=="movie") return new Quick {
            Kind=s=="ночь" || s=="night"?"night":"movie", Value=minutes };
        int tone=s=="теплый" || s=="warm"?4:s=="норма" || s=="normal"?5:s=="холодный" || s=="cool"?8:0;
        return tone==0 || minutes!=0?null:new Quick{Kind="color",Value=tone};
    }
}

partial class Luma
{
    Window palette;
    readonly List<string> recentCommands=new List<string>();
    Profile commandUndo;
    string undoScreen;

    bool ExecuteCommand(string raw)
    {
        var c=Quick.Parse(raw,preferences.Profiles);
        if (c==null || ModeBusy()) return false;
        int n=c.Value;
        if (c.Kind=="undo")
        {
            if (temporary!=null) DismissRule();
            else if (commandUndo!=null && undoScreen==monitors.Id)
            {
                if (commandUndo.Brightness>=0) Queue(Panel.Brightness,commandUndo.Brightness);
                else Queue(Panel.ColorPreset,commandUndo.Color);
                commandUndo=null;
            }
            else {RestartSchedule();learnPause=DateTime.MinValue;}
            return true;
        }
        if (c.Kind=="pause") { PauseSchedule(n);learnPause=DateTime.Now.AddMinutes(n);return true; }
        if (c.Kind=="hz")
        {
            if (rates==null || !rates.Options.Contains(n) || n==rates.Current) return false;
            ShowPanel();BeginRate(n);return true;
        }
        if (c.Kind=="level" || c.Kind=="step" || c.Kind=="color")
        {
            if (c.Kind=="color" ? !ExtendedControls || !colors.ContainsKey(color) : !light.IsEnabled) return false;
            commandUndo=c.Kind=="color"?new Profile {Name="Возврат",Color=color}:new Profile {Name="Возврат",Brightness=(int)light.Value};
            undoScreen=monitors.Id;
            if (c.Kind=="color") Queue(Panel.ColorPreset,n);
            else if (c.Kind=="step") ChangeBy(n);
            else { Queue(Panel.Brightness,n);showIndicator=true; }
            return true;
        }
        Profile profile;
        if (c.Kind.StartsWith("profile")) profile=preferences.Profiles[int.Parse(c.Kind.Substring(7))];
        else if (c.Kind=="night") profile=preferences.NightProfile??new Profile{Name="Ночной",Brightness=preferences.NightLevel,Color=4};
        else profile=new Profile{Name="Кино",Brightness=35,Color=5};
        StartCommandHold(profile,n);
        return true;
    }
    async void StartCommandHold(Profile p,int minutes)
    {
        starting=new Hold { Until=minutes==0?DateTime.MaxValue:DateTime.Now.AddMinutes(minutes) };
        try { await SwitchMode(p,null,false); }
        finally { starting=null; }
    }

    void OpenCommands()
    {
        if (editing || installing || closing || trial!=0) return;
        if (palette!=null) { palette.Activate();return; }
        var body=new StackPanel();
        var box=new TextBox { MaxLength=70,BorderThickness=new Thickness(0),FontSize=21,
            Background=Paint("#191D26"),Foreground=Paint("#F6F7FC"),CaretBrush=Paint("#FFCB6D"),Margin=new Thickness(4,10,4,12) };
        var hint=new TextBlock { Text="Команда   ·   Enter для запуска   ·   Esc для выхода",Foreground=Paint("#BBC6DA") };
        body.Children.Add(hint);body.Children.Add(box);
        var list=new StackPanel();body.Children.Add(list);
        Action<string> go=cmd=>{
            if (!ExecuteCommand(cmd)) { hint.Text="Команда недоступна. Проверьте ввод и монитор.";return; }
            recentCommands.Remove(cmd);recentCommands.Insert(0,cmd);
            if (recentCommands.Count>6) recentCommands.RemoveAt(6);
            if (palette!=null) palette.Close();
        };
        Action suggest=delegate
        {
            list.Children.Clear();
            var items=recentCommands.Concat(preferences.Profiles.Select(p=>p.Name)).Concat(
                new[]{"50","+10","240гц","тёплый","ночь","кино 2ч","пауза 30м","вернуть","warm","night","pause 30m","undo"});
            foreach (var t in items.Distinct().Where(t=>t.IndexOf(box.Text,StringComparison.OrdinalIgnoreCase)>=0).Take(6))
                list.Children.Add(Tile(t,false,()=>go(t)));
        };
        suggest();
        box.TextChanged+=delegate {suggest();};
        box.PreviewKeyDown+=(s,e)=>{ if(e.Key==Key.Escape) palette.Close(); else if(e.Key==Key.Enter) go(box.Text.Trim()); };
        palette=new Window { Width=398,SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterScreen,
            WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,Topmost=true,ShowInTaskbar=false,AllowsTransparency=true,
            Background=Brushes.Transparent,Content=new Border { Background=Paint("#191D26"),BorderBrush=Paint("#454C5D"),
            BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(18),Padding=new Thickness(20),Child=body } };
        palette.Resources.MergedDictionaries.Add(win.Resources);
        palette.Closing+=delegate {palette=null;};
        palette.Deactivated+=delegate {if (palette!=null) palette.Close();};
        palette.Show();box.Focus();FadeIn(body);
    }
}
