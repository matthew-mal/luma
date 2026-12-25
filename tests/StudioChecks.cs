using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;

partial class Luma
{
    public static void CheckStudio(string root)
    {
        var w = new Luma(root);
        w.Setup();
        w.ToggleSettings();
        foreach (var page in pages) w.OpenTab(page);
        w.PickGroup(2);
        w.Get<Slider>("Bias").Value = -15;
        w.Get<CheckBox>("Cinema").IsChecked = true;
        w.Get<CheckBox>("Measure").IsChecked = true;
        w.Get<CheckBox>("DarkClock").IsChecked = true;
        w.Get<CheckBox>("UseRing").IsChecked = true;
        w.Get<CheckBox>("ParallelPlan").IsChecked = true;
        w.Get<TextBox>("DarkFrom").Text = "23:00";
        w.Get<TextBox>("DarkTo").Text = "06:00";
        w.SaveSettings();
        w.scheduleTimer.Stop();
        Expect(!w.editing && w.pending.Count==0,"studio save");
        var s = Preferences.Import(w.configPath).Tools;
        Expect(s.Group==2 && s.Offset==-15 && s.Video && s.Stats && s.Clock && s.Ring && s.Background,"1.9 XML");
        Expect(s.Darkness(DateTime.Today,false)==30 && s.Darkness(DateTime.Today.AddHours(6),false)==0,"overnight shade");
        Expect(OffsetLevel(60,-15)==45 && OffsetLevel(99,20)==100 && OffsetLevel(5,-20)==0 &&
            MatchesGroup(1,0) && MatchesGroup(3,3) && !MatchesGroup(3,2) && !MatchesGroup(0,0),"groups");
        Expect(Panel.ValidControl(0x12,70,100) && Panel.ValidControl(0x60,17,18) &&
            !Panel.ValidControl(0x60,19,18) && !Panel.ValidControl(0xdc,1,1) && !Panel.ValidControl(0x87,6,5),"hardware allow list");
        Expect(Sector(0,-95)==0 && Sector(90,-45)==1 && Sector(0,100)==3 && Sector(-100,48)==4 && Sector(3,2)==-1,"radial");
        var app = new AppObservation { Fullscreen=true,Foreground="VLC" };
        var movie = w.MatchSession(app,false);
        Expect(movie != null && movie.Target.Name=="Кино" && w.MatchSession(app,false)==movie,"video stable");
        var explicitRule = new AppRule { Trigger = AppRule.Fullscreen, App = "vlc" };
        w.preferences.Rules.Add(new AppRule { Trigger = AppRule.AnyFull });
        Expect(w.MatchSession(app,true)==movie,"video before generic fullscreen");
        w.preferences.Rules.Add(explicitRule);
        Expect(w.MatchSession(app,true)==explicitRule,"player rule before video");
        w.preferences.Rules.Clear();
        Expect(w.ShadeAmount(new Peer { Options=w.preferences },DateTime.Today)==0,"no shade without rescue key");
        app.Foreground="chrome";
        Expect(w.MatchSession(app,false)==null,"browser opt-in");
        w.preferences.Tools.Browsers=true;
        Expect(w.MatchSession(app,false)==movie,"browser video");
        app.Fullscreen=false;
        Expect(w.MatchSession(app,false)==null,"video end");
        Expect(AdvanceFocus(25,60,false,5)==25 && AdvanceFocus(25,20,true,5)==25 &&
            AdvanceFocus(25,300,false,5)==0 && AdvanceFocus(25,0,false,5)==26,"breaks pause and reset");
        var now = DateTime.Now;
        w.CurrentHour(now).Add(42,"Work"); w.CountSwitch();
        w.SaveUsage(); w.history.Clear(); w.LoadUsage();
        Expect(w.history.Values.Sum(h=>h.Total)==42 && w.history.Values.Sum(h=>h.Changes)==1,"local usage");
        w.DrawUsage();
        Expect(w.Get<Canvas>("UsageChart").Children.Count==24,"hourly graph");
        string path = "Luma.exe." + Guid.NewGuid().ToString("N") + ".bak";
        Expect(OldUpdate(path,"Luma.exe",now.AddDays(-8),now) && !OldUpdate(path,"Luma.exe",now,now)
            && !OldUpdate("Luma.exe.previous","Luma.exe",now.AddDays(-10),now),"cleanup guards");
        var legacy=XElement.Load(w.configPath);
        legacy.Element("studio").Remove();
        legacy.Save(w.configPath);
        var old = Preferences.Import(w.configPath).Tools;
        Expect(!old.Ring && !old.Video && !old.Stats && !old.Breaks && !old.Clock && old.Group==0,"1.8 defaults");
        File.Delete(w.configPath);
        File.Delete(w.HistoryFile);
        w.win.Close();
    }
}
