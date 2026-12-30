using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Naro
{
    internal sealed class LanDevice
    {
        public string alias, version, deviceModel, deviceType, fingerprint, protocol;
        public int port;
        public bool announce;
        public string Address { get; set; }
        public override string ToString(){return alias+" · "+Address+":"+port;}
    }

    internal sealed class LanFile
    {
        public string id, fileName, fileType;
        public string sha256 {get;set;}
        public long size;
        [ScriptIgnore] public string Path {get;set;}
    }

    internal sealed class LanOffer
    {
        public LanDevice info {get;set;}
        public Dictionary<string,LanFile> files {get;set;}
    }
    internal sealed class LanTokens
    {
        public string sessionId;
        public Dictionary<string,string> files=new Dictionary<string,string>();
    }

    internal static class LanProtocol
    {
        internal const int Port=53317;
        internal const string Api="/api/localsend/v2/";
        internal static JavaScriptSerializer Json {get{return new JavaScriptSerializer{MaxJsonLength=512*1024,RecursionLimit=10};}}
        internal static string Hash(byte[] bytes)
        {
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
        }
        internal static X509Certificate2 Identity(string file)
        {
            if(!File.Exists(file)){
                using(var key=new RSACng(2048)){
                    var request=new CertificateRequest("CN=Naro LocalSend",key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
                    using(var cert=request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1),DateTimeOffset.UtcNow.AddYears(5))){
                        var bytes=ProtectedData.Protect(cert.Export(X509ContentType.Pfx,""),null,DataProtectionScope.CurrentUser);
                        using(var output=File.Open(file,FileMode.CreateNew,FileAccess.Write))output.Write(bytes,0,bytes.Length);
                    }
                }
            }
            return new X509Certificate2(ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser),"",X509KeyStorageFlags.UserKeySet);
        }
        internal static LanDevice Description(X509Certificate2 cert,int port)
        {
            return new LanDevice{alias=Environment.MachineName,deviceType="desktop",deviceModel="Windows",version="2.0",
                fingerprint=Hash(cert.RawData),port=port,protocol="https"};
        }
        internal static bool Local(IPAddress ip)
        {
            var b=ip.GetAddressBytes();
            return b.Length==4 && (b[0]==10 || (b[0]==172 && b[1]>=16 && b[1]<=31) ||
                (b[0]==192 && b[1]==168) || (b[0]==169 && b[1]==254) || IPAddress.IsLoopback(ip));
        }
        internal static string Name(string value)
        {
            if(string.IsNullOrWhiteSpace(value) || value.Length>180 || value!=value.Trim() ||
                value.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || value.EndsWith(".") ||
                value.Any(c=>char.IsControl(c) || char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format) ||
                System.Text.RegularExpressions.Regex.IsMatch(value.Split('.')[0].TrimEnd(),@"^(CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³])$",System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                throw new InvalidDataException(L.T("lan.name"));
            return value;
        }
    }

    internal sealed class LanStatusException : WebException
    {
        internal readonly int Code;
        internal LanStatusException(int code):base("HTTP "+code){Code=code;}
    }

    internal sealed class LanClient
    {
        private readonly X509Certificate2 identity;
        private readonly LanDevice self;
        internal LanClient(X509Certificate2 cert,int port=LanProtocol.Port)
        {identity=cert;self=LanProtocol.Description(cert,port);}

        private string Post(LanDevice peer,string endpoint,object body,LanFile file,CancellationToken cancel,Action<long> progress)
        {
            IPAddress ip;
            if(!IPAddress.TryParse(peer.Address,out ip) || !LanProtocol.Local(ip) || peer.port<1 || peer.port>65535)
                throw new ArgumentException(L.T("lan.address"));
            bool register=endpoint=="register";
            string observed=null;
            using(var tcp=new TcpClient())
            using(cancel.Register(tcp.Close)){
                try{
                    cancel.ThrowIfCancellationRequested();
                    var connect=tcp.BeginConnect(ip,peer.port,null,null);
                    using(var pending=connect.AsyncWaitHandle)
                        if(!pending.WaitOne(4500))throw new WebException("LocalSend",WebExceptionStatus.Timeout);
                    tcp.EndConnect(connect);
                    tcp.SendTimeout=tcp.ReceiveTimeout=register?4500:30000;
                    // iOS advertises only its own issuer. Explicitly select our local
                    // identity instead of letting Schannel filter out self-signed keys.
                    using(var tls=new System.Net.Security.SslStream(tcp.GetStream(),false,
                        (sender,cert,chain,error)=>{
                            if(cert==null)return false;
                            observed=LanProtocol.Hash(cert.GetRawCertData());
                            return register || observed==peer.fingerprint;
                        },(sender,host,certs,remote,issuers)=>identity)){
                        tls.AuthenticateAsClient(ip.ToString(),new X509CertificateCollection{identity},
                            System.Security.Authentication.SslProtocols.Tls12,false);
                        var data=file==null?Encoding.UTF8.GetBytes(LanProtocol.Json.Serialize(body)):null;
                        string header="POST "+LanProtocol.Api+endpoint+" HTTP/1.1\r\nHost: "+ip+":"+peer.port+
                            "\r\nConnection: close\r\nContent-Type: "+(file==null?"application/json":"application/octet-stream")+
                            "\r\nContent-Length: "+(file==null?data.Length:file.size)+"\r\n\r\n";
                        var bytes=Encoding.ASCII.GetBytes(header);
                        tls.Write(bytes,0,bytes.Length);
                        if(file==null)tls.Write(data,0,data.Length);
                        else using(var input=File.OpenRead(file.Path)){
                            if(input.Length!=file.size)throw new IOException(file.fileName);
                            var block=new byte[81920];int n;
                            while((n=input.Read(block,0,block.Length))!=0){
                                cancel.ThrowIfCancellationRequested();
                                tls.Write(block,0,n);progress(n);
                            }
                        }
                        if(endpoint.StartsWith("prepare-upload"))tls.ReadTimeout=125000;
                        var result=Response(tls,cancel);
                        if(register)peer.fingerprint=observed;
                        return result;
                    }
                }catch(Exception e){
                    cancel.ThrowIfCancellationRequested();
                    if(e is WebException)throw;
                    throw new WebException(e.Message,e);
                }
            }
        }

        private static string Response(Stream input,CancellationToken cancel)
        {
            int budget=16384,code;
            string[] status=LanReceiver.Line(input,ref budget).Split(' ');
            if(status.Length<2 || !status[0].StartsWith("HTTP/1.") || !int.TryParse(status[1],out code))
                throw new InvalidDataException();
            if(code==204)return null;
            if(code!=200)throw new LanStatusException(code);
            long length=-1;
            bool chunked=false;
            for(;;){
                string line=LanReceiver.Line(input,ref budget);
                if(line=="")break;
                var parts=line.Split(new[]{':'},2);
                if(parts.Length!=2)throw new InvalidDataException();
                if(parts[0].Equals("Content-Length",StringComparison.OrdinalIgnoreCase) &&
                    (!long.TryParse(parts[1],out length) || length<0))throw new InvalidDataException();
                if(parts[0].Equals("Transfer-Encoding",StringComparison.OrdinalIgnoreCase))
                    chunked=parts[1].Trim().Equals("chunked",StringComparison.OrdinalIgnoreCase);
            }
            using(var output=new MemoryStream()){
                const int max=524288;
                if(chunked || length>=0)LanReceiver.Transfer(input,output,chunked?-1:length,max,()=>cancel.IsCancellationRequested,null);
                else{
                    var block=new byte[8192];int n;
                    while((n=input.Read(block,0,block.Length))>0){
                        if(output.Length+n>max)throw new InvalidDataException();
                        output.Write(block,0,n);
                    }
                }
                return Encoding.UTF8.GetString(output.ToArray());
            }
        }

        internal LanDevice Register(string ip,int port,CancellationToken cancel)
        {
            var probe=new LanDevice{Address=ip,port=port};
            var device=LanProtocol.Json.Deserialize<LanDevice>(Post(probe,"register",self,null,cancel,null));
            if(device==null || string.IsNullOrEmpty(probe.fingerprint) || string.IsNullOrWhiteSpace(device.alias) ||
                device.alias.Length>80 || device.alias.Any(char.IsControl) || device.version==null || !device.version.StartsWith("2."))
                throw new InvalidDataException();
            device.Address=ip;device.port=port;device.fingerprint=probe.fingerprint;
            return device;
        }
        internal void Send(LanDevice peer,string[] paths,string pin,CancellationToken cancel,Action<string> progress)
        {
            var offer=new LanOffer{info=self,files=new Dictionary<string,LanFile>()};
            foreach(var path in paths){
                var info=new FileInfo(path);
                if(!info.Exists)throw new IOException(L.T("lan.zip")+" · "+path);
                var id=Guid.NewGuid().ToString("N");
                offer.files.Add(id,new LanFile{id=id,fileName=LanProtocol.Name(info.Name),size=info.Length,
                    Path=path,fileType=System.Web.MimeMapping.GetMimeMapping(info.Name)});
            }
            var json=Post(peer,"prepare-upload"+(string.IsNullOrEmpty(pin)?"":"?pin="+Uri.EscapeDataString(pin)),offer,null,cancel,null);
            if(json==null){progress(L.T("lan.done"));return;}
            var session=LanProtocol.Json.Deserialize<LanTokens>(json);
            if(session==null || string.IsNullOrEmpty(session.sessionId) || session.files==null)throw new InvalidDataException();
            string query="?sessionId="+Uri.EscapeDataString(session.sessionId);
            long total=offer.files.Values.Where(x=>session.files.ContainsKey(x.id)).Sum(x=>x.size),done=0;
            var results=new List<string>();
            try{
                foreach(var file in offer.files.Values){
                    string token;
                    if(!session.files.TryGetValue(file.id,out token)){
                        results.Add("− "+file.fileName);
                        continue;
                    }
                    int prior=-1;
                    Post(peer,"upload"+query+"&fileId="+Uri.EscapeDataString(file.id)+"&token="+Uri.EscapeDataString(token),
                        null,file,cancel,bytes=>{
                            done+=bytes;
                            int percent=(int)(100.0*done/Math.Max(1,total));
                            if(prior!=percent){prior=percent;progress(file.fileName+" · "+percent+"%");}
                        });
                    results.Add("✓ "+file.fileName);
                }
                progress(string.Join(Environment.NewLine,results));
            }catch{
                try{using(var limit=new CancellationTokenSource(3000))Post(peer,"cancel"+query,new{},null,limit.Token,null);}catch(Exception){}
                throw;
            }
        }
    }
}
