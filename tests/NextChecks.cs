using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Authentication;
using System.Text;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Controls;

partial class Luma
{
    static string LocalRequest(Remote server,string action,string key)
    {
        using(var client=new TcpClient("127.0.0.1",server.Port))
        using(var ssl=new SslStream(client.GetStream(),false,(o,c,ch,e)=>{
            using(var sha=SHA256.Create()) return c!=null &&
                BitConverter.ToString(sha.ComputeHash(c.GetRawCertData())).Replace("-",":")==server.Fingerprint;
        }))
        {
            client.ReceiveTimeout=6000;
            ssl.AuthenticateAsClient("127.0.0.1",null,SslProtocols.Tls12,false);
            string request=(action==null?"GET /":"POST /api")+" HTTP/1.1\r\nHost: 127.0.0.1:"+server.Port+
                "\r\nOrigin: "+server.Origin+"\r\nX-Luma-Action: "+action+"\r\nX-Luma-Key: "+key+"\r\nContent-Length: 0\r\n\r\n";
            var bytes=Encoding.ASCII.GetBytes(request);
            ssl.Write(bytes,0,bytes.Length);
            var s=new StreamReader(ssl).ReadToEnd();
            Expect(s.StartsWith("HTTP/1.1 200 OK"),"local HTTPS");
            return s.Substring(s.IndexOf("\r\n\r\n",StringComparison.Ordinal)+4);
        }
    }

    public static void CheckNext(string root)
    {
        var w=new Luma(root);
        w.Setup();
        var p=new Preferences();
        var a=new Profile {Name="Работа",Brightness=33,Scene=new Scene { Contrast=65,Shade=20,All=true,Silent=true }};
        p.Profiles.Add(a);
        var c=new Condition{Start=1320,End=240,Full=true,Multi=true};
        c.Rule.Target=a;c.Rule.App="vlc";
        p.Next.Conditions.Add(c);
        p.Next.Images.Add(new ImagePreset{Name="Test",Values=new[]{65,55,50,45,2}});
        p.Next.Learn=p.Next.Adapt=p.Next.Dial=p.Next.Palette=true;
        var state=new AppObservation {Fullscreen=true,Foreground="VLC"};
        var t=new DateTime(2026,1,5,0,0,0);
        Expect(c.Matches(state,t,2,false,null,t) && !c.Matches(state,t,1,false,null,t) &&
            !c.Matches(state,t.AddHours(4),2,false,null,t),"conditions AND overnight");
        w.preferences=p;
        w.ToggleSettings();
        w.OpenTab("Builder");
        w.SaveSettings();w.scheduleTimer.Stop();
        Expect(!w.editing,"save 2.0 editor");
        Expect(w.Get<Grid>("Dial").Visibility==Visibility.Visible && w.light.Visibility==Visibility.Collapsed &&
            Grid.GetColumn(w.Get<Button>("NightMode"))==2 && Grid.GetColumn(w.Get<Button>("CommandPrompt"))==1,"dial and command positions");
        var saved=Preferences.Import(w.configPath);
        Expect(saved.Next.Palette && saved.Next.Dial && saved.Next.Adapt && saved.Next.Images.Count==1 &&
            saved.Next.Conditions.Single().Rule.Target==saved.Profiles.Single() && saved.Profiles[0].Scene.Contrast==65 &&
            saved.Profiles[0].Scene.All && saved.Profiles[0].Scene.Silent,"scene round trip");
        var copy=saved.Profiles[0].Copy();
        copy.Scene.Contrast=0;
        Expect(saved.Profiles[0].Scene.Contrast==65,"scene editor isolation");
        var old=XElement.Load(w.configPath);
        old.Element("features").Remove();
        old.Descendants("scene").Remove();
        old.Save(w.configPath);
        Expect(!Preferences.Import(w.configPath).Next.Learn,"1.9 defaults");
        var h=new Habits();
        for(int i=0;i<3;i++){h.Add(t.AddDays(i),10);h.Add(t.AddDays(i).AddHours(12),70);}
        h.Add(t.AddDays(5),99);
        Expect(h.Level(t.AddHours(6))==40 && h.Level(t.AddHours(18))==40 && h.Level(t.AddDays(6))==99 &&
            h.Days(t)==3 && h.Days(t.AddDays(5))==1,"weekday interpolation");
        var restored=new Habits();restored.Load(h.Xml(),t.AddDays(7));
        Expect(restored.Level(t)==10,"learning save");
        Expect(Quick.Parse("работа 2ч",p.Profiles).Value==120 && Quick.Parse("warm",p.Profiles).Value==4 &&
            Quick.Parse("240 Гц",p.Profiles).Value==240 && Quick.Parse("-5",p.Profiles).Value==-5 &&
            Quick.Parse("кино 300ч",p.Profiles)==null && Quick.Parse("101",p.Profiles)==null,"bilingual parsing");
        w.PrepareBoot(false);
        Expect(File.ReadAllText(w.configPath)==File.ReadAllText(Path.Combine(w.BeforeTwo,"settings.xml")),"pre-upgrade copy");
        for(int i=0;i<3;i++) w.PrepareBoot(false);
        Expect(w.safeMode,"safe mode");
        w.ClearBoot();
        File.Delete(Path.Combine(w.BeforeTwo,"settings.xml"));
        Directory.Delete(w.BeforeTwo);
        File.Delete(w.configPath);
        var hour=w.CurrentHour(DateTime.Now);
        hour.Add(50,"=formula");hour.Rates[240]=1;hour.Rested=1;
        Expect(Hour.Read(hour.Xml(t)).Rates[240]==1 && w.UsageCsv().Contains("'=formula"),"CSV & refresh stats");
        w.win.Close();

        Expect(Remote.Private(IPAddress.Parse("192.168.1.3")) && !Remote.Private(IPAddress.Parse("8.8.8.8")),"LAN scope");
        using(var service=new Remote(IPAddress.Loopback,cmd=>"ok-"+cmd))
        {
            string url=service.Invite(),token=url.Split('#')[1];
            Expect(PhoneQr(url).PixelWidth>=29,"embedded QR");
            Expect(!service.OriginOk("127.0.0.1:"+service.Port,"https://other.invalid"),"foreign origin");
            Expect(LocalRequest(service,null,null).Contains("Подключение"),"mobile UI");
            string key=LocalRequest(service,"pair",token).Split(' ')[0];
            Expect(LocalRequest(service,"pair",token)=="denied" && LocalRequest(service,"b-50",key)=="pending","one-use, no writes");
            var device=service.Devices().Single();
            service.Approve(device,true);
            Expect(LocalRequest(service,"b-50",key)=="ok-b-50","approved command");
            service.Approve(device,false);
            Expect(LocalRequest(service,"state",key)=="denied","revoke");
        }
        Console.WriteLine("OK: 2.0 migration, scenes, AND rules, commands, habits, boot guard, CSV, QR and loopback TLS pairing/revocation");
    }
}
