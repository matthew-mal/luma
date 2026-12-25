using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Reflection;

// Short-lived LAN service. No files, cookies, credentials or command line are exposed.
sealed class Remote : IDisposable
{
    internal sealed class Client
    {
        public string Token,Address,Code;
        public bool Accepted;
        public DateTime Until,Last;
    }
    readonly List<Client> clients=new List<Client>();
    readonly object gate=new object();
    readonly TcpListener listener;
    readonly X509Certificate2 certificate;
    readonly Func<string,string> handle;
    readonly SemaphoreSlim capacity=new SemaphoreSlim(6);
    readonly string page;
    public readonly string Origin,Fingerprint;
    public readonly IPAddress Address;
    public readonly int Port;
    volatile bool stopped;
    public readonly DateTime Deadline=DateTime.UtcNow.AddHours(8);
    string invite;
    DateTime expires;
    public static bool Private(IPAddress ip)
    {
        var b=ip.GetAddressBytes();
        return b.Length==4 && (b[0]==10 || b[0]==192 && b[1]==168 || b[0]==172 && b[1]>=16 && b[1]<=31);
    }
    static string RandomKey()
    {
        byte[] bytes=new byte[24];
        using (var rng=RandomNumberGenerator.Create()) rng.GetBytes(bytes);
        return Convert.ToBase64String(bytes).Replace('/','_').Replace('+','-');
    }
    public Remote(IPAddress address,Func<string,string> action)
    {
        if (!Private(address) && !address.Equals(IPAddress.Loopback)) throw new ArgumentException();
        Address=address;
        handle=action;
        using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Phone.html")))
            page=reader.ReadToEnd();
        using(var key=new RSACng(2048))
        {
            var req=new CertificateRequest("CN=Luma LAN",key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
            var san=new SubjectAlternativeNameBuilder();
            san.AddIpAddress(address);
            req.CertificateExtensions.Add(san.Build());
            req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false,false,0,true));
            req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") },false));
            using(var cert=req.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5),DateTimeOffset.UtcNow.AddDays(1)))
                certificate=new X509Certificate2(cert.Export(X509ContentType.Pfx));
        }
        using(var sha=SHA256.Create()) Fingerprint=BitConverter.ToString(sha.ComputeHash(certificate.RawData)).Replace("-",":");
        listener=new TcpListener(address,0);
        listener.Start(8);
        Port=((IPEndPoint)listener.LocalEndpoint).Port;
        Origin="https://"+address+":"+Port;
        Task.Run((Action)Listen);
    }
    public string Invite()
    {
        lock(gate)
        {
            clients.RemoveAll(c=>!c.Accepted || c.Until<DateTime.UtcNow);
            invite=RandomKey();
            expires=DateTime.UtcNow.AddMinutes(3);
            return Origin+"/#"+invite;
        }
    }
    public bool Inviting {get { lock(gate) return invite!=null && expires>DateTime.UtcNow;}}
    public Client[] Devices()
    {
        lock(gate)
        {
            clients.RemoveAll(c=>c.Until<=DateTime.UtcNow);
            return clients.ToArray();
        }
    }
    public void Approve(Client c,bool yes)
    {
        lock(gate)
        {
            if (!yes) clients.Remove(c);
            else if(clients.Contains(c) && c.Until>DateTime.UtcNow)
            {
                c.Accepted=true;
                c.Until=Deadline;
            }
        }
    }
    internal string Request(string ip,string key,string command)
    {
        Client client;
        lock(gate)
        {
            var now=DateTime.UtcNow;
            clients.RemoveAll(c=>c.Until<=now);
            if (stopped || now>=Deadline || string.IsNullOrEmpty(key)) return "denied";
            if(command=="pair" && invite==key && expires>now && clients.Count<6)
            {
                invite=null;
                client=new Client { Token=RandomKey(),Address=ip,Until=now.AddMinutes(2),
                    Code=BitConverter.ToUInt32(Convert.FromBase64String(RandomKey().Replace('_','/').Replace('-','+')),0).ToString("D10").Substring(4) };
                clients.Add(client);
                return client.Token+" "+client.Code;
            }
            client=clients.Find(c=>c.Token==key && c.Address==ip);
            if(client==null) return "denied";
            if(!client.Accepted) return "pending";
            if((now-client.Last).TotalMilliseconds<160) return "busy";
            client.Last=now;
        }
        return handle(command);
    }
    void Listen()
    {
        while (!stopped)
        {
            try
            {
                var socket=listener.AcceptTcpClient();
                if(!capacity.Wait(0)) {socket.Close();continue;}
                Task.Run(delegate
                {
                    try
                    {
                        using(socket)
                        using(var deadline=new Timer(o=>socket.Close(),null,12000,Timeout.Infinite)) Serve(socket);
                    }
                    catch(Exception) {}
                    finally {capacity.Release();}
                });
            }
            catch(Exception) {break;}
        }
    }
    internal bool OriginOk(string host,string from)
    {
        return "https://"+host==Origin && from==Origin;
    }
    void Serve(TcpClient socket)
    {
        var ip=((IPEndPoint)socket.Client.RemoteEndPoint).Address;
        if(!Private(ip) && !(IPAddress.IsLoopback(Address) && IPAddress.IsLoopback(ip))) return;
        socket.ReceiveTimeout=socket.SendTimeout=4500;
        using (var secure=new SslStream(socket.GetStream(),false))
        {
            secure.AuthenticateAsServer(certificate,false,SslProtocols.Tls12,false);
            var end=DateTime.UtcNow.AddSeconds(6);
            var bytes=new byte[8192];
            int len=0;
            while(len<bytes.Length && DateTime.UtcNow<end)
            {
                int n=secure.Read(bytes,len,bytes.Length-len);
                if(n==0) return;
                len+=n;
                if(len>=4 && Encoding.ASCII.GetString(bytes,len-4,4)=="\r\n\r\n") break;
            }
            string header=Encoding.ASCII.GetString(bytes,0,len);
            if(!header.EndsWith("\r\n\r\n")) return;
            var lines=header.Split(new[]{"\r\n"},StringSplitOptions.RemoveEmptyEntries);
            var fields=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(string l in lines.Skip(1))
            {
                int i=l.IndexOf(':');
                if(i<=0) return;
                fields.Add(l.Substring(0,i),l.Substring(i+1).Trim());
            }
            if ("https://"+fields["Host"]!=Origin || fields.ContainsKey("Transfer-Encoding") ||
                fields.ContainsKey("Content-Length") && fields["Content-Length"]!="0") return;
            bool home=lines[0]=="GET / HTTP/1.1";
            string data;
            if(home) data=page;
            else if(lines[0]=="POST /api HTTP/1.1" && OriginOk(fields["Host"],fields["Origin"]))
                data=Request(ip.ToString(),fields["X-Luma-Key"],fields["X-Luma-Action"]);
            else return;
            byte[] result=Encoding.UTF8.GetBytes(data);
            string start="HTTP/1.1 200 OK\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nX-Content-Type-Options: nosniff\r\n"+
                "Content-Security-Policy: default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'\r\n"+
                "Connection: close\r\nContent-Type: "+(home?"text/html":"text/plain")+"; charset=utf-8\r\nContent-Length: "+result.Length+"\r\n\r\n";
            var prefix=Encoding.ASCII.GetBytes(start);
            secure.Write(prefix,0,prefix.Length);
            secure.Write(result,0,result.Length);
        }
    }
    public void Dispose()
    {
        stopped=true; listener.Stop();
        lock(gate) {clients.Clear();invite=null;}
        certificate.Dispose();
    }
}
