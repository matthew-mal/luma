using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Collections;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Web.Script.Serialization;
using System.Threading.Tasks;

partial class Luma
{
    Remote remote;
    string phoneList;
    static Assembly qrModule;
    static BitmapSource PhoneQr(string url)
    {
        if (qrModule==null)
        {
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("QRCoder.dll"))
            using(var buffer=new MemoryStream()) { stream.CopyTo(buffer);qrModule=Assembly.Load(buffer.ToArray()); }
        }
        var type=qrModule.GetType("QRCoder.QRCodeGenerator");
        var generate=type.GetMethods().First(m=>m.Name=="GenerateQrCode" && m.GetParameters()[0].ParameterType==typeof(string));
        var args=generate.GetParameters().Select(p=>p.DefaultValue).ToArray();
        args[0]=url;args[1]=Enum.Parse(type.GetNestedType("ECCLevel"),"M");
        using(var code=(IDisposable)generate.Invoke(null,args))
        {
            var matrix=(IList)code.GetType().GetProperty("ModuleMatrix").GetValue(code);
            int size=matrix.Count;
            byte[] data=new byte[size*size];
            for(int y=0;y<size;y++)
                for(int x=0;x<size;x++) data[y*size+x]=(byte)(((BitArray)matrix[y])[x]?0:255);
            return BitmapSource.Create(size,size,96,96,PixelFormats.Gray8,null,data,size);
        }
    }

    void SetupPhone()
    {
        On("PhoneEnd",delegate { StopPhone();ShowPhone(); });
        On("PhoneNew",NewInvite);
    }
    void StopPhone()
    {
        var old=remote;
        remote=null;
        if(old!=null) old.Dispose();
        phoneList=null;
        Get<Image>("PairImage").Source=null;
        Get<StackPanel>("Paired").Children.Clear();
        Get<TextBlock>("Fingerprint").Text="";
    }
    void NewInvite()
    {
        if(remote==null) return;
        try
        {
            Get<Image>("PairImage").Source=PhoneQr(remote.Invite());
            phoneList=null;
            ShowPhone();
        }
        catch(Exception) { StopPhone();Notice("Не удалось создать QR-код."); }
    }
    bool phoneStarting;
    async void StartPhone(IPAddress ip)
    {
        if(remote!=null || phoneStarting || safeMode || installing || closing) return;
        if (System.Windows.MessageBox.Show(settings,"Разрешить пульт в этой сети на 8 часов? Подключайтесь только в доверенной сети и сверяйте сертификат и код на обоих устройствах.",
            "Luma · "+ip,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
        phoneStarting=true;
        Get<TextBlock>("PhoneState").Text="Создание временного сертификата…";
        try
        {
            Remote service=null;
            service=await Task.Run(()=>new Remote(ip,cmd=>(string)win.Dispatcher.Invoke(new Func<string>(()=>
                remote==service && service!=null ? PhoneAction(cmd) : "denied"))));
            if(closing || installing || !editing || activeTab!="Mobile") {service.Dispose();return;}
            remote=service;
            NewInvite();
        }
        catch(Exception) {StopPhone();Get<TextBlock>("PhoneState").Text="Не удалось открыть пульт на этом адресе.";}
        finally {phoneStarting=false;}
    }
    void ShowPhone()
    {
        bool on=remote!=null;
        ShowSection("PhoneEnd",on);
        ShowSection("PhoneNew",on);
        ShowSection("Interfaces",!on);
        ShowSection("PairImage",on && remote.Inviting);
        var state=Get<TextBlock>("PhoneState");
        if (!on)
        {
            var list=Get<StackPanel>("Interfaces");
            list.Children.Clear();
            if(safeMode) {state.Text="В безопасном режиме пульт выключен.";return;}
            try
            {
                foreach(var nic in NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up &&
                    (n.NetworkInterfaceType==NetworkInterfaceType.Ethernet || n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211)))
                    foreach(var ip in nic.GetIPProperties().UnicastAddresses.Select(a=>a.Address).Where(Remote.Private))
                        list.Children.Add(Tile("Включить · "+nic.Name+" · "+ip,false,()=>StartPhone(ip)));
            }
            catch(Exception) {list.Children.Clear();}
            state.Text=list.Children.Count==0?"Подключитесь к частной сети IPv4.":"Пульт выключен. Выберите домашнюю сеть.";
            return;
        }
        Get<TextBlock>("Fingerprint").Text="SHA-256\n"+remote.Fingerprint;
        RefreshClients();
    }
    void RefreshClients()
    {
        if(remote==null || !editing || activeTab!="Mobile") return;
        var devices=remote.Devices();
        bool pairing=remote.Inviting;
        string ids=pairing+string.Join(",",devices.Select(x=>x.Token+x.Accepted));
        if(phoneList==ids) return;
        phoneList=ids;
        ShowSection("PairImage",pairing);
        var requested=devices.FirstOrDefault(d=>!d.Accepted);
        Get<TextBlock>("PhoneState").Text=requested!=null?"Сверьте код "+requested.Code+" и подтвердите ниже.":remote.Origin+(pairing?" · отсканируйте QR":" · запросите QR для нового устройства");
        var list=Get<StackPanel>("Paired");
        list.Children.Clear();
        foreach(var c in devices)
        {
            list.Children.Add(new TextBlock {Text=c.Address+"   ·   "+(c.Accepted?"доступ до "+c.Until.ToLocalTime().ToString("HH:mm"):"сверьте код "+c.Code)});
            if(!c.Accepted) list.Children.Add(Tile("Код совпадает · разрешить",true,delegate {remote.Approve(c,true);RefreshClients();
                if(c.Accepted && tray!=null)tray.ShowBalloonTip(3500,"Luma","Подключено устройство · "+c.Address,System.Windows.Forms.ToolTipIcon.Info);}));
            list.Children.Add(Tile(c.Accepted?"Отозвать доступ":"Отклонить",false,delegate {remote.Approve(c,false);RefreshClients();}));
        }
    }
    DateTime lastPhone;
    int mobileShade=-1;
    string PhoneAction(string command)
    {
        if (closing || installing || safeMode) return "denied";
        var devices=attached.Where(x=>!x.Mirrored).ToArray();
        if (command!="state")
        {
            if (ModeBusy() || !command.Contains("-")) return "busy";
            var parts=command.Split('-');
            int n;
            if(parts.Length!=2 || !int.TryParse(parts[1],out n) || n<0) return "denied";
            if(parts[0]=="b" && n<=100 && light.IsEnabled) Queue(Panel.Brightness,n);
            else if(parts[0]=="g" && n<=100 && preferences.Tools.Group!=0)
            {
                Get<Slider>("GroupLight").Value=n;
                SetGroupLight();
            }
            else if(parts[0]=="d" && n<=80 && !Suspended && keys!=null && keys.RescueBound)
            {
                shadeSuspended=false;mobileShade=n;DrawShades(DateTime.Now);
            }
            else if(parts[0]=="s" && n<devices.Length)SelectMonitor(devices[n]);
            else if(parts[0]=="t" && (n==15 || n==30 || n==60) && ExtendedControls)
            {
                if(alarms.Any(a=>a.Kind==0 && a.Screen==monitors.Id) ||
                    !ScheduleAlarm(0,DateTime.Now.AddMinutes(n),0))return "busy";
            }
            else if(parts[0]=="cancel" && n==0)
            {
                alarms.RemoveAll(a=>a.Kind==0 && a.Screen==monitors.Id);
                DrawTimers();
            }
            else if(parts[0]=="c" && ExtendedControls && colors.ContainsKey(n)) Queue(Panel.ColorPreset,n);
            else if(parts[0]=="p" && n<preferences.Profiles.Count) ApplyProfile(n);
            else if(parts[0]=="r" && rates!=null && rates.Options.Contains(n) && rates.Current!=n) {ShowPanel();BeginRate(n);}
            else if(parts[0]=="n" && n==0) ChangeTemporary(null,!nightOn);
            else if(parts[0]=="u" && n==0 && temporary!=null) DismissRule();
            else return "busy";
            lastPhone=DateTime.Now;
        }
        var power=alarms.FirstOrDefault(a=>a.Kind==0 && a.Screen==monitors.Id);
        Peer peer;
        return new JavaScriptSerializer().Serialize(new {name=ScreenName,devices=devices.Select(x=>monitors.Title(x)).ToArray(),
            screen=Array.FindIndex(devices,x=>x.Id==monitors.Id),group=preferences.Tools.Group==0?-1:Value("GroupLight"),
            shade=monitors.Id!=null && peers.TryGetValue(monitors.Id,out peer)?ShadeAmount(peer,DateTime.Now):0,
            power=power==null?"":power.At.ToString("HH:mm"),last=lastPhone==DateTime.MinValue?"":lastPhone.ToString("HH:mm:ss"),
            light=(int)light.Value,canLight=light.IsEnabled,
            color=color,extended=ExtendedControls,hz=rates==null?0:rates.Current,options=rates==null?new int[0]:rates.Options.ToArray(),
            profiles=preferences.Profiles.Select(p=>p.Name).ToArray(),night=nightOn,undo=temporary!=null,
            info=editing?"Закройте настройки на ПК":trial!=0?"Подтвердите частоту на ПК":Reason() });
    }
}
