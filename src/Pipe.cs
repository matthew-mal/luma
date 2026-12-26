using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Security.Principal;
using System.Security.AccessControl;
using System.Runtime.InteropServices;

// Per-logon, local IPC. No shells, paths, scripts or general command execution.
sealed class LocalCommands : IDisposable
{
    readonly string name;
    readonly Func<string,string> receive;
    volatile bool stopped;
    NamedPipeServerStream server;
    static SecurityIdentifier Owner { get {using(var w=WindowsIdentity.GetCurrent()) return w.User;} }
    internal static string Name
    {
        get { using(var p=System.Diagnostics.Process.GetCurrentProcess())return "Luma."+Owner.Value+"."+p.SessionId; }
    }
    public LocalCommands(string channel,Func<string,string> action)
    {
        name=channel;receive=action;
        new Thread(Serve){ IsBackground=true,Name="Luma commands" }.Start();
    }
    static string Read(Stream s)
    {
        byte[] buffer=new byte[512];
        for(int i=0;i<buffer.Length;i++)
        {
            int b=s.ReadByte();
            if(b<0)break;
            if(b==10)return Encoding.UTF8.GetString(buffer,0,i);
            buffer[i]=(byte)b;
        }
        throw new InvalidDataException();
    }
    static void Write(Stream s,string text)
    {
        byte[] data=Encoding.UTF8.GetBytes(text+"\n");
        s.Write(data,0,data.Length);s.Flush();
    }
    void Serve()
    {
        var security=new PipeSecurity();
        security.SetAccessRuleProtection(true,false);
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid,null),
            PipeAccessRights.FullControl,AccessControlType.Deny));
        security.AddAccessRule(new PipeAccessRule(Owner,PipeAccessRights.FullControl,AccessControlType.Allow));
        while(!stopped)
        {
            try
            {
                using(var pipe=new NamedPipeServerStream(name,PipeDirection.InOut,1,PipeTransmissionMode.Byte,
                    PipeOptions.None,512,512,security))
                {
                    server=pipe;
                    if(stopped)return;
                    pipe.WaitForConnection();
                    using(var timeout=new Timer(o=>pipe.Dispose(),null,4000,Timeout.Infinite))
                    {
                        string cmd=Read(pipe);
                        if(!stopped) Write(pipe,receive(cmd));
                    }
                }
            }
            catch(Exception){if(!stopped) Thread.Sleep(150);}
        }
    }
    public static string Send(string channel,string command)
    {
        using(var pipe=new NamedPipeClientStream(".",channel,PipeDirection.InOut,PipeOptions.None,TokenImpersonationLevel.Identification))
        using(var timeout=new Timer(o=>pipe.Dispose(),null,4500,Timeout.Infinite))
        {
            pipe.Connect(1800);Write(pipe,command);return Read(pipe);
        }
    }
    public void Dispose()
    {
        stopped=true;
        var current=server;
        if(current!=null)current.Dispose();
    }
    [DllImport("kernel32.dll")]static extern bool AttachConsole(int process);
    static string[] names={"--brightness","--refresh","--temperature","--scene","--night","--restore","--status"};
    public static bool IsCommand(string[] args){return args.Length>0 && names.Contains(args[0]);}
    public static int Run(string[] args)
    {
        string reply;
        try
        {
            int k=Array.IndexOf(names,args[0]);
            if(args.Length!=(k<4?2:1) || args.Any(s=>s.Length>80 || s.Any(char.IsControl)))return 2;
            reply=Send(Name,string.Join(" ",args));
        }
        catch(Exception){reply="ERROR Start Luma 2.1 or later in the tray.";}
        try { AttachConsole(-1);Console.WriteLine(reply); } catch(Exception){}
        return reply.StartsWith("OK ")?0:1;
    }
}

partial class Luma
{
    string DispatchCommand(string raw)
    {
        if(installing || closing || !studioRunning)return "ERROR unavailable";
        if(raw=="--status")return "OK "+new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(
            new { version=Releases.Installed.ToString(3),brightness=confirmedLevel,refresh=rates==null?0:rates.Current,
                color=color,paused=Suspended,connected=ddc });
        if(ModeBusy() || safeMode)return "ERROR busy";
        string[] parts=raw.Split(new[]{' '},2);
        if(parts.Length==1)
        {
            if(raw=="--night"){ if(!nightOn) ChangeTemporary(null,true); }
            else if(raw=="--restore")ExecuteCommand("undo");
            else return "ERROR invalid";
            return "OK queued";
        }
        int n;
        if(parts[0]=="--scene")
        {
            int index=preferences.Profiles.FindIndex(p=>string.Equals(p.Name,parts[1],StringComparison.OrdinalIgnoreCase));
            if(index<0)return "ERROR unknown scene";
            StartCommandHold(preferences.Profiles[index],0);
        }
        else if(!int.TryParse(parts[1],out n))return "ERROR number expected";
        else if(parts[0]=="--brightness" && n>=-100 && n<=100 && light.IsEnabled)
        {
            if(parts[1].StartsWith("+") || parts[1].StartsWith("-"))ChangeBy(n);
            else if(n>=0)Queue(Panel.Brightness,n);
            else return "ERROR level";
        }
        else if(parts[0]=="--refresh" && rates!=null && rates.Options.Contains(n))
        { if(rates.Current!=n){ShowPanel();BeginRate(n);} }
        else if(parts[0]=="--temperature" && n>=2700 && n<=6500 && ExtendedControls && selectedMonitor!=null && color==11 && temporary==null)
            ApplyTint(n,false,true);
        else return "ERROR unavailable setting";
        return "OK queued";
    }
}
