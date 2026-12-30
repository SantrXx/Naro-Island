using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Naro
{
    internal sealed class LanReceiver : IDisposable
    {
        private readonly X509Certificate2 certificate;
        private readonly string root;
        private readonly TcpListener listener;
        private readonly CancellationTokenSource stop=new CancellationTokenSource();
        private readonly SemaphoreSlim slots=new SemaphoreSlim(6);
        private readonly object gate=new object();
        private readonly Func<LanOffer,string,IEnumerable<string>> choose;
        private readonly Action<string,string> saved;
        internal Action<LanDevice> Registered;
        private readonly Func<bool> allowed;
        private readonly string pin;
        private int failures;
        private DateTime retry;
        internal readonly LanDevice Info;
        private Session active;
        internal bool Busy { get { lock(gate)return active!=null && (active.Writing.Count!=0 || DateTime.UtcNow-active.Last<TimeSpan.FromMinutes(3)); } }
        private class Session
        {
            public string Address;
            public LanOffer Offer;
            public LanTokens Tokens=new LanTokens{sessionId=Guid.NewGuid().ToString("N")};
            public DateTime Last=DateTime.UtcNow;
            public HashSet<string> Writing=new HashSet<string>();
            public bool Cancelled;
        }

        internal LanReceiver(IPAddress ip,int port,X509Certificate2 cert,string directory,
            Func<LanOffer,string,IEnumerable<string>> select,Action<string,string> completed,Func<bool> canReceive,string secret)
        {
            root=Path.GetFullPath(directory);certificate=cert;choose=select;saved=completed;allowed=canReceive;pin=secret;
            listener=new TcpListener(ip,port);
            listener.ExclusiveAddressUse=true;
            listener.Start(8);
            Info=LanProtocol.Description(cert,((IPEndPoint)listener.LocalEndpoint).Port);
            Task.Run((Action)Listen);
        }
        private void Listen()
        {
            while(!stop.IsCancellationRequested){
                try{
                    var socket=listener.AcceptTcpClient();
                    if(!slots.Wait(0)){socket.Close();continue;}
                    Task.Run(()=>{
                        try{Serve(socket);}catch(Exception){}finally{socket.Close();slots.Release();}
                    });
                }catch(SocketException){return;}catch(ObjectDisposedException){return;}
            }
        }
        public void Dispose()
        {
            stop.Cancel();
            listener.Stop();
            lock(gate){if(active!=null)active.Cancelled=true;}
        }

        private static void Reply(Stream stream,int code,object value=null)
        {
            var bytes=value==null?new byte[0]:Encoding.UTF8.GetBytes(LanProtocol.Json.Serialize(value));
            var header=Encoding.ASCII.GetBytes("HTTP/1.1 "+code+(code==200?" OK":" Status")+
                "\r\nContent-Type: application/json\r\nConnection: close\r\nContent-Length: "+bytes.Length+"\r\n\r\n");
            stream.Write(header,0,header.Length);
            if(bytes.Length!=0)stream.Write(bytes,0,bytes.Length);
        }
        internal static string Line(Stream stream,ref int budget)
        {
            var line=new StringBuilder();
            while(--budget>0){
                int c=stream.ReadByte();
                if(c<0)throw new EndOfStreamException();
                if(c==10)return line.ToString().TrimEnd('\r');
                line.Append((char)c);
            }
            throw new InvalidDataException();
        }
        private void Serve(TcpClient socket)
        {
            var ip=((IPEndPoint)socket.Client.RemoteEndPoint).Address;
            if(!LanProtocol.Local(ip) || !allowed())return;
            socket.ReceiveTimeout=socket.SendTimeout=30000;
            using(stop.Token.Register(socket.Close))
            using(var tls=new SslStream(socket.GetStream(),false)){
                tls.AuthenticateAsServer(certificate,false,SslProtocols.Tls12,false);
                using(var stream=new BufferedStream(tls,16384)){
                    int budget=16384;
                    var top=Line(stream,ref budget).Split(' ');
                    if(top.Length!=3 || !top[1].StartsWith(LanProtocol.Api,StringComparison.Ordinal)){Reply(stream,400);return;}
                    var uri=new Uri("https://localhost"+top[1]);
                    string action=uri.AbsolutePath.Substring(LanProtocol.Api.Length);
                    var args=System.Web.HttpUtility.ParseQueryString(uri.Query);
                    long length=-1;
                    bool expect=false,chunked=false;
                    while(true){
                        var h=Line(stream,ref budget);
                        if(h.Length==0)break;
                        int index=h.IndexOf(':');
                        if(index<1){Reply(stream,400);return;}
                        var key=h.Substring(0,index).ToLowerInvariant();
                        string value=h.Substring(index+1).Trim();
                        if(key=="transfer-encoding"){
                            if(chunked || !value.Equals("chunked",StringComparison.OrdinalIgnoreCase)){Reply(stream,400);return;}
                            chunked=true;
                        }
                        if(key=="expect")expect=value.ToLowerInvariant()=="100-continue";
                        if(key=="content-length" && (length!=-1 || !long.TryParse(value,out length) || length<0)){Reply(stream,400);return;}
                    }
                    if(action=="info" && top[0]=="GET"){Reply(stream,200,Info);return;}
                    if(top[0]!="POST" || (chunked && length>=0) || (!chunked && length<0 && action!="cancel")){Reply(stream,400);return;}
                    if(expect){
                        var response=Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");
                        stream.Write(response,0,response.Length);stream.Flush();
                    }
                    string address=ip.ToString();
                    if(action=="cancel"){
                        lock(gate){
                            if(active==null || active.Address!=address || active.Tokens.sessionId!=args["sessionId"]){Reply(stream,403);return;}
                            active.Cancelled=true;active=null;
                        }
                        Reply(stream,200);return;
                    }
                    if(action=="upload"){
                        Receive(stream,address,args["sessionId"],args["fileId"],args["token"],length);return;
                    }
                    if(length>524288){Reply(stream,400);return;}
                    byte[] body;
                    using(var buffer=new MemoryStream()){
                        Transfer(stream,buffer,length,524288,()=>stop.IsCancellationRequested,null);
                        body=buffer.ToArray();
                    }
                    if(action=="register"){
                        var registered=Registered;
                        if(registered!=null){
                            var peer=LanProtocol.Json.Deserialize<LanDevice>(Encoding.UTF8.GetString(body));
                            if(peer!=null && peer.protocol=="https" && peer.port>0 && peer.port<=65535 &&
                                !string.IsNullOrWhiteSpace(peer.alias) && peer.alias.Length<=80 && !peer.alias.Any(char.IsControl)){
                                peer.Address=address;
                                peer.fingerprint=null; // Never trust a certificate identity from JSON.
                                registered(peer);
                            }
                        }
                        Reply(stream,200,Info);return;
                    }
                    if(action!="prepare-upload"){Reply(stream,404);return;}
                    try{Prepare(stream,address,args["pin"],LanProtocol.Json.Deserialize<LanOffer>(Encoding.UTF8.GetString(body)));}
                    catch(Exception){Reply(stream,400);}
                }
            }
        }

        internal static long Transfer(Stream input,Stream output,long length,long max,Func<bool> cancelled,HashAlgorithm digest)
        {
            long written=0;
            byte[] buffer=new byte[81920];
            do{
                long count=length;
                if(length<0){
                    int header=256;
                    var size=Line(input,ref header).Split(';')[0];
                    if(!long.TryParse(size,System.Globalization.NumberStyles.AllowHexSpecifier,System.Globalization.CultureInfo.InvariantCulture,out count) ||
                        count<0)throw new InvalidDataException();
                    if(count==0){
                        int trailer=4096;
                        while(Line(input,ref trailer).Length>0){}
                        break;
                    }
                }
                if(count>max-written)throw new InvalidDataException();
                while(count>0){
                    if(cancelled())throw new OperationCanceledException();
                    int n=input.Read(buffer,0,(int)Math.Min(count,buffer.Length));
                    if(n==0)throw new EndOfStreamException();
                    output.Write(buffer,0,n);
                    if(digest!=null)digest.TransformBlock(buffer,0,n,buffer,0);
                    count-=n;written+=n;
                }
                if(length<0 && (input.ReadByte()!=13 || input.ReadByte()!=10))throw new InvalidDataException();
            }while(length<0);
            return written;
        }

        private void Prepare(Stream stream,string address,string supplied,LanOffer offer)
        {
            if(offer==null || offer.info==null || offer.files==null || offer.files.Count==0 || offer.files.Count>500 ||
                string.IsNullOrWhiteSpace(offer.info.alias) || offer.info.alias.Length>80 || offer.info.alias.Any(char.IsControl)){
                Reply(stream,400);return;
            }
            foreach(var pair in offer.files){
                if(pair.Key.Length==0 || pair.Key.Length>128 || pair.Key!=pair.Value.id || pair.Value.size<0)throw new InvalidDataException();
                LanProtocol.Name(pair.Value.fileName);
            }
            var next=new Session{Address=address,Offer=offer};
            lock(gate){
                if(!string.IsNullOrEmpty(pin)){
                    if(DateTime.UtcNow<retry){Reply(stream,429);return;}
                    if(pin!=supplied){
                        if(!string.IsNullOrEmpty(supplied) && ++failures>=5){retry=DateTime.UtcNow.AddMinutes(1);failures=0;}
                        Reply(stream,401);return;
                    }
                    failures=0;
                }
                if(active!=null && (active.Writing.Count!=0 || DateTime.UtcNow-active.Last<TimeSpan.FromMinutes(3))){
                    Reply(stream,409);return;
                }
                active=next;
            }
            bool accepted=false;
            try{
                var ids=choose(offer,address);
                if(ids!=null)foreach(string id in ids)if(offer.files.ContainsKey(id))next.Tokens.files[id]=Guid.NewGuid().ToString("N");
                if(next.Tokens.files.Count==0){Reply(stream,403);return;}
                Directory.CreateDirectory(root);
                CheckRoot();
                long total=next.Tokens.files.Keys.Sum(id=>offer.files[id].size);
                if(new DriveInfo(Path.GetPathRoot(root)).AvailableFreeSpace<total){Reply(stream,507);return;}
                lock(gate){
                    if(next.Cancelled || stop.IsCancellationRequested)return;
                    next.Last=DateTime.UtcNow;
                    Reply(stream,200,next.Tokens);stream.Flush();accepted=true;
                }
            }finally{if(!accepted)lock(gate){if(active==next)active=null;}}
        }

        private void CheckRoot()
        {
            if((File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
        }
        private void Receive(Stream input,string address,string session,string id,string token,long length)
        {
            Session item;LanFile file;
            lock(gate){
                item=active;
                string expected;
                if(item==null || item.Address!=address || item.Tokens.sessionId!=session || id==null ||
                   !item.Tokens.files.TryGetValue(id,out expected) || expected!=token){Reply(input,403);return;}
                file=item.Offer.files[id];
                if((length>=0 && file.size!=length) || !item.Writing.Add(id)){Reply(input,400);return;}
            }
            var temp=Path.Combine(root,Guid.NewGuid().ToString("N")+".partial");
            bool owned=false;
            try{
                CheckRoot();
                using(var sha=SHA256.Create()){
                    using(var output=File.Open(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                        owned=true;
                        if(Transfer(input,output,length,file.size,()=>{lock(gate)return item.Cancelled;},sha)!=file.size)
                            throw new EndOfStreamException();
                    }
                    sha.TransformFinalBlock(new byte[0],0,0);
                    if(!string.IsNullOrEmpty(file.sha256) && !string.Equals(file.sha256,BitConverter.ToString(sha.Hash).Replace("-",""),StringComparison.OrdinalIgnoreCase)){
                        Reply(input,422);return;
                    }
                }
                string target;
                lock(gate){
                    if(item.Cancelled || stop.IsCancellationRequested || !allowed())return;
                    CheckRoot();
                    target=FileOperations.Unique(Path.Combine(root,LanProtocol.Name(file.fileName)),p=>File.Exists(p)||Directory.Exists(p));
                    File.Move(temp,target);owned=false;
                    item.Last=DateTime.UtcNow;
                    item.Tokens.files.Remove(id);
                    if(item.Tokens.files.Count==0 && active==item)active=null;
                }
                Reply(input,200);
                saved(target,file.fileType);
            }finally{
                lock(gate)item.Writing.Remove(id);
                if(owned)File.Delete(temp);
            }
        }
    }
}
