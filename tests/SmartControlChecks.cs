using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Controls;

partial class Luma
{
    public static void CheckSmartControl(string root)
    {
        var w=new Luma(root);
        w.Setup();
        var p=new Preferences();
        p.Look.Mode=3;
        p.Look.Theme=9;
        var s=p.Smart;
        s.AutoRate=s.PerApp=s.Beta=true;
        s.Hz=new[]{165,240,120,60};
        s.Order="201";s.Presets[0]="Вечер";s.Exclude="ignore.exe";
        p.Profiles.Add(new Profile {Name="Demo",Brightness=40,Tint=1,Glyph=2});
        var old=p.ToXml();old.Element("smart").Remove();
        old.Save(w.configPath);
        Expect(!Preferences.Import(w.configPath).Smart.AutoRate,"old smart defaults");
        File.Delete(w.configPath);
        w.preferences=p;
        w.ToggleSettings();
        foreach(string id in new[]{"Center","AutoHz","Tint","Clockwork","Dock","Adapt","Profile","System"})w.OpenTab(id);
        w.Simulate();
        Expect(w.Get<StackPanel>("DockSurface").Visibility==Visibility.Visible &&
            w.Get<StackPanel>("Blocks").Visibility==Visibility.Collapsed,"Dock layout");
        w.Get<Button>("CloneScene").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        w.MoveProfile(w.draft,0);
        w.SaveSettings();w.scheduleTimer.Stop();
        Expect(!w.editing,"smart editor saves");
        var saved=Preferences.Import(w.configPath);
        Expect(saved.Smart.Hz.SequenceEqual(s.Hz) && saved.Smart.Order=="201" && saved.Smart.Presets[0]=="Вечер" &&
            saved.Smart.Beta && saved.Smart.PerApp && saved.Look.Mode==3 &&
            saved.Profiles.Count==2 && saved.Profiles[0].Name=="Demo 2" && saved.Profiles[0].Tint==1,"smart roundtrip");
        var app=new AppObservation {Foreground="vlc",Fullscreen=true};
        Expect(RateKind(s,p.Tools,app,999)==2,"video priority");
        app.Foreground="game";Expect(RateKind(s,p.Tools,app,999)==1,"fullscreen priority");
        app.Foreground="ignore";Expect(RateKind(s,p.Tools,app,0)==-1,"rate exclusion");
        app.Foreground="notepad";app.Fullscreen=false;
        Expect(RateKind(s,p.Tools,app,301)==3 && RateKind(s,p.Tools,app,1)==0,"idle rate");
        var now=DateTime.Today.AddHours(22);
        Expect(AlarmTime("00:15",now)==DateTime.Today.AddDays(1).AddMinutes(15) &&
            AlarmTime("30",now)==now.AddMinutes(30),"alarm rollover");
        Expect(SolarTint(4500,1095,420,1080)==5500 && SolarTint(4500,600,420,1080)==6500,"sunset warmth");
        var rgb=new[]{50,52,48};
        Expect(TintValues(rgb,6500).SequenceEqual(rgb) && TintValues(rgb,2700)[2]<20,"RGB bounds");
        var h=new Habits();
        h.AddContext("test","work",now,41);h.Fixed[Schedule.Weekday(now)>=5?46:22]=57;
        var copy=new Habits();copy.Load(h.Xml(),now);
        Expect(copy.Level(now)==57 && copy.Contexts["test"].Level(now)==41,"app and manual graph");
        w.temporary=new Profile();w.activeRule=new AppRule();w.activeOverride=new Profile();
        Expect(!w.SceneControlsRate,"brightness-only automatic scene allows auto Hz");
        w.activeOverride.Hz=165;
        Expect(w.SceneControlsRate,"explicit scene Hz has priority");
        w.temporary=w.activeOverride=null;w.activeRule=null;
        w.preferences=p;w.lastWindow=app;
        for(int i=0;i<3;i++)w.habits.AddContext(MonitorTarget.Key("notepad"),"work",now.AddDays(-7*i),41);
        w.habits.Fixed[Schedule.Weekday(now)>=5?22:46]=57;
        Expect(w.Suggestion(now)==41,"weekend overrides independent of weekday app learning");
        w.habits=new Habits();
        s.Order="102";p.Automatic=true;
        var command=new AppRule{App="notepad",Trigger=AppRule.Active,Target=p.Profiles[0]};
        var rule=new Condition {Start=1,End=1439};rule.Rule.App="notepad";rule.Rule.Target=p.Profiles[0];
        p.Next.Conditions.Add(rule);p.Rules.Add(command);w.preferences=p;
        Expect(w.Decide(app,now,true)==command,"app priority");
        s.Order="012";Expect(w.Decide(app,now,true)==rule.Rule,"condition priority");
        var beta=Releases.Candidate(new Version(2,1,0,0),
            "[{\"prerelease\":true,\"draft\":false,\"tag_name\":\"v2.1.1\"},{\"prerelease\":true,\"draft\":true,\"tag_name\":\"v4.0.0\"}]");
        Expect(beta==new Version(2,1,1,0),"beta excludes drafts");
        bool invalid=false;
        try {Releases.VerifySignature(beta,new byte[1],new byte[384]);}
        catch(InvalidDataException){invalid=true;}
        Expect(invalid,"unsigned manifest rejected");
        var channel=LocalCommands.Name+".test."+Guid.NewGuid().ToString("N");
        using(var bus=new LocalCommands(channel,c=>c=="--status"?"OK 21":"ERROR"))
            Expect(LocalCommands.Send(channel,"--status")=="OK 21","local command IPC");
        Expect(!w.DiagnosticText().Contains("notepad") && !w.DiagnosticText().Contains(root),"anonymous diagnostic export");
        File.Delete(w.configPath);
        w.win.Close();
        Console.WriteLine("OK: 2.1 Dock, smart XML, scene copy/order, rate policy, timers, RGB, app learning, priority, beta filter, signature rejection, local IPC, privacy");
    }
}
