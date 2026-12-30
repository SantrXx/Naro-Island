using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;

namespace Naro
{
    internal static partial class SelfTest
    {
        internal static int TestLan(string directory)
        {
            var report=new StringBuilder();
            var root=Directory.CreateDirectory(Path.Combine(directory,Guid.NewGuid().ToString("N"))).FullName;
            try{
                foreach(var name in new[]{"..","../x","file:stream","CON.txt","abc.","C:\\out","x\u202eexe"}){
                    bool invalid=false;try{LanProtocol.Name(name);}catch(InvalidDataException){invalid=true;}
                    Assert(invalid,"Reject unsafe name "+name,report);
                }
                foreach(var test in new[]{"3\r\nabc\r\n1\r\nd\r\n0\r\n\r\n","5\r\nabcde\r\n0\r\n\r\n","3\r\nab"}){
                    using(var source=new MemoryStream(Encoding.ASCII.GetBytes(test)))
                    using(var output=new MemoryStream()){
                        bool ok=false;
                        try{ok=LanReceiver.Transfer(source,output,-1,4,()=>false,null)==4 && Encoding.ASCII.GetString(output.ToArray())=="abcd";}
                        catch(EndOfStreamException){}catch(InvalidDataException){}
                        Assert(ok==test.Contains("abc\r\n"),"Chunked upload, cap and truncation",report);
                    }
                }
                using(var a=LanProtocol.Identity(Path.Combine(root,"a.dat")))
                using(var b=LanProtocol.Identity(Path.Combine(root,"b.dat")))
                using(var timeout=new CancellationTokenSource(30000)){
                    var token=timeout.Token;
                    foreach(bool reverse in new[]{false,true}){
                        var folder=Path.Combine(root,reverse?"a":"b");
                        Directory.CreateDirectory(folder);
                        string path=Path.Combine(root,"Заметка 1.txt");
                        File.WriteAllText(path,"Проверка");
                        File.WriteAllText(Path.Combine(folder,Path.GetFileName(path)),"existing");
                        string pin=reverse?"123456":null;
                        using(var server=new LanReceiver(IPAddress.Loopback,0,reverse?a:b,folder,
                            (offer,address)=>offer.files.Keys.Take(1).ToArray(),(p,mime)=>{},()=>true,pin)){
                            var client=new LanClient(reverse?b:a);
                            var device=client.Register("127.0.0.1",server.Info.port,token);
                            Assert(device.fingerprint==server.Info.fingerprint,"Register peer with certificate fingerprint",report);
                            if(reverse){
                                bool required=false;
                                try{client.Send(device,new[]{path},null,token,x=>{});}
                                catch(LanStatusException ex){required=ex.Code==401;}
                                Assert(required,"Sender gets 401 before PIN",report);
                            }
                            if(!reverse){
                                bool busy=false;
                                try{using(new LanReceiver(IPAddress.Loopback,server.Info.port,b,folder,(o,ip)=>null,(p,m)=>{},()=>true,null)){}}
                                catch(System.Net.Sockets.SocketException){busy=true;}
                                Assert(busy,"Occupied TCP port is reported",report);
                                var large=Path.Combine(root,"cancel.bin");
                                using(var data=File.Create(large))data.SetLength(4*1024*1024);
                                using(var cancel=CancellationTokenSource.CreateLinkedTokenSource(token)){
                                    bool aborted=false;
                                    try{client.Send(device,new[]{large},null,cancel.Token,x=>cancel.Cancel());}
                                    catch(Exception){aborted=cancel.IsCancellationRequested;}
                                    SpinWait.SpinUntil(()=>!Directory.EnumerateFiles(folder,"*.partial").Any(),3000);
                                    Assert(aborted && !File.Exists(Path.Combine(folder,"cancel.bin")) && !Directory.EnumerateFiles(folder,"*.partial").Any(),
                                        "Cancel during upload clears partial data before retry",report);
                                }
                                File.Delete(large);
                            }
                            string status=null;
                            client.Send(device,reverse?new[]{path,path}:new[]{path},pin,token,x=>status=x);
                            Assert(File.ReadAllText(Path.Combine(folder,"Заметка 1 (2).txt"))=="Проверка" &&
                                File.ReadAllText(Path.Combine(folder,"Заметка 1.txt"))=="existing" &&
                                !Directory.EnumerateFiles(folder,"*.partial").Any() && (!reverse || status.Contains("−")),
                                reverse?"HTTPS B to A, PIN and partial acceptance":"HTTPS A to B, duplicate and Cyrillic",report);
                            device.fingerprint=new string('0',64);
                            bool rejected=false;
                            try{client.Send(device,new[]{path},pin,token,x=>{});}catch(WebException){rejected=true;}
                            Assert(rejected,"Reject wrong TLS pin",report);
                        }
                    }
                }
                return 0;
            }catch(Exception e){report.AppendLine("FAIL  "+e);return 1;}
            finally{File.WriteAllText(Path.Combine(root,"lan.txt"),report.ToString());}
        }
    }
}
