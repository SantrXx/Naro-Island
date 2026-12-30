using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Naro
{
    internal sealed partial class PreferencesWindow
    {
        private readonly ComboBox lanMode=new ComboBox();
        private readonly PasswordBox lanPin=new PasswordBox{MaxLength=6,MinWidth=100};
        private StackPanel LanSettings(Settings settings)
        {
            lanMode.ItemsSource=new[]{L.T("lan.off"),L.T("lan.send"),L.T("lan.both")};
            lanMode.SelectedIndex=Math.Max(0,Math.Min(2,settings.LanMode));
            try{lanPin.Password=settings.LanPin??"";}
            catch(System.Security.Cryptography.CryptographicException){lanMode.SelectedIndex=0;}
            catch(FormatException){lanMode.SelectedIndex=0;}
            var help=Ui.Hint(L.T("lan.help"));
            help.TextWrapping=TextWrapping.Wrap;
            return Section("LocalSend",Field("LocalSend",lanMode),Field(L.T("lan.recpin"),lanPin),help);
        }
    }

    internal sealed partial class NaroWindow
    {
        private readonly List<LanReceiver> receivers=new List<LanReceiver>();
        private LanDiscovery advertising;
        private X509Certificate2 lanCertificate;
        private Task<X509Certificate2> pendingCertificate;
        private int lanGeneration;
        private bool receivingOffer;
        private async Task<X509Certificate2> LanIdentity()
        {
            if(lanCertificate!=null)return lanCertificate;
            if(pendingCertificate==null)pendingCertificate=Task.Run(()=>LanProtocol.Identity(store.FileAt("lan.identity")));
            try{return lanCertificate=await pendingCertificate;}
            finally{pendingCertificate=null;}
        }

        private void StopLan()
        {
            lanGeneration++;
            if(advertising!=null){advertising.Dispose();advertising=null;}
            foreach(var receiver in receivers)receiver.Dispose();
            receivers.Clear();
        }
        private async void ConfigureLan()
        {
            StopLan();
            if(testMode || quitting || settings.LanMode!=2)return;
            int version=lanGeneration;
            try{
                var ips=await Task.Run(()=>LanDiscovery.Interfaces(true));
                if(version!=lanGeneration || quitting)return;
                if(ips.Length==0)throw new IOException(L.T("lan.private"));
                var cert=await LanIdentity();
                if(version!=lanGeneration || quitting)return;
                var directory=Path.Combine(DownloadsDirectory(),"Naro");
                foreach(var ip in ips){
                    try{
                        receivers.Add(new LanReceiver(ip,LanProtocol.Port,cert,directory,
                            (offer,address)=>Dispatcher.Invoke(()=>Incoming(offer,address,version)),
                            (path,mime)=>Dispatcher.BeginInvoke(new Action(()=>ReceivedFile(path,mime))),
                            ()=>version==lanGeneration && LanDiscovery.Interfaces(true).Contains(ip),settings.LanPin));
                    }catch(System.Net.Sockets.SocketException ex){Tell("LocalSend",ip+" · "+ex.Message,true);}
                }
                if(receivers.Count==0)return;
                advertising=new LanDiscovery(LanProtocol.Description(cert,LanProtocol.Port),ips,true,null);
                advertising.Announce(false);
                SetStatus(L.T("lan.listen")+" · "+string.Join(", ",ips.Select(x=>x.ToString())));
            }catch(Exception ex){if(version==lanGeneration)Tell("LocalSend",ex.Message,true);}
        }

        private void ReceivedFile(string path,string mime)
        {
            if(quitting)return;
            Tell("LocalSend",Path.GetFileName(path),true,path);
            if(dialogDepth>0 || !string.Equals(mime,"text/plain",StringComparison.OrdinalIgnoreCase))return;
            dialogDepth++;
            try{
                var buffer=new char[65537];
                int n;
                using(var stream=File.OpenRead(path)){
                    if(stream.Length>65536)return;
                    using(var reader=new StreamReader(stream,new System.Text.UTF8Encoding(false,true)))n=reader.ReadBlock(buffer,0,buffer.Length);
                }
                if(n>65536 || n==0)return;
                string text=new string(buffer,0,n);
                var dialog=ToolWindow("LocalSend");
                var body=Ui.Editor(text,L.T("lan.incoming"),135);body.IsReadOnly=true;
                dialog.Content=Ui.Card(Ui.Stack(body,Ui.Row(Ui.Button(L.T("copy"),async()=>await CopyText(text)),Ui.Button(L.T("close"),dialog.Close))));
                dialog.ShowDialog();
            }catch(Exception ex){SetStatus(ex.Message);}
            finally{dialogDepth--;}
        }

        private IEnumerable<string> Incoming(LanOffer offer,string address,int version)
        {
            if(receivingOffer || quitting || version!=lanGeneration || dialogDepth!=0)return null;
            receivingOffer=true;dialogDepth++;
            try{
                var choices=offer.files.Values.Select(f=>new CheckBox{Tag=f.id,Content=f.fileName+" · "+L.T("files.bytes",f.size),IsChecked=true}).ToArray();
                var dialog=ToolWindow("LocalSend");
                var title=Ui.Text(L.T("lan.offer",offer.info.alias+" ("+address+")",choices.Length,offer.files.Values.Sum(f=>f.size)),14,"Ink",true);
                title.TextWrapping=TextWrapping.Wrap;
                var files=new ScrollViewer{MaxHeight=280,Content=Ui.Stack(choices),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,12,0,12)};
                var select=Ui.Button(L.T("lan.select"),()=>{
                    files.MaxHeight=280;
                    if(choices.Length>0)choices[0].Focus();
                });
                files.MaxHeight=choices.Length>1?110:280;
                select.Visibility=choices.Length>1?Visibility.Visible:Visibility.Collapsed;
                var accept=Ui.Button(L.T("lan.accept"),()=>dialog.DialogResult=true,true);
                var reject=Ui.Button(L.T("lan.reject"),()=>dialog.DialogResult=false);
                reject.IsCancel=true;
                dialog.Content=Ui.Card(Ui.Stack(title,Ui.Hint(Path.Combine(DownloadsDirectory(),"Naro")),files,Ui.Row(reject,select,accept)));
                var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(110)};
                timer.Tick+=(s,e)=>dialog.Close();
                timer.Start();
                try{
                    if(dialog.ShowDialog()!=true || version!=lanGeneration)return null;
                    return choices.Where(c=>c.IsChecked==true).Select(c=>(string)c.Tag).ToArray();
                }finally{timer.Stop();}
            }finally{receivingOffer=false;dialogDepth--;}
        }

        private async void SendFiles(string[] paths)
        {
            if(settings.LanMode==0){
                if(!Confirm(L.T("lan.confirm")))return;
                try{settings.LanMode=1;store.Write("settings.json",settings);}
                catch(Exception ex){settings.LanMode=0;Tell("LocalSend",ex.Message,true);return;}
            }
            dialogDepth++;
            using(var lifetime=new CancellationTokenSource())
            {
                LanDiscovery discovery=null;
                try{
                    var cert=await LanIdentity();
                    var client=new LanClient(cert);
                    var win=ToolWindow("LocalSend");
                    var help=Ui.Hint(L.T("lan.help"));help.TextWrapping=TextWrapping.Wrap;
                    var state=Ui.Hint(L.T("lan.choose"));state.TextWrapping=TextWrapping.Wrap;
                    var address=Ui.Entry("","IPv4");address.Tag="192.168.1.10:53317";
                    var devices=new StackPanel();
                    var pin=new PasswordBox{MaxLength=12,Width=100};
                    var remember=new CheckBox{Content=L.T("lan.remember"),IsChecked=true,Margin=new Thickness(0,5,0,9)};
                    var pinRow=Ui.Row(Ui.Text("PIN  "),pin);
                    pinRow.Visibility=Visibility.Collapsed;
                    string pinHost=null;
                    var saved=store.Read<List<LanDevice>>("devices.json");
                    var seen=new HashSet<string>();
                    var cancel=Ui.Button(L.T("close"),win.Close);
                    cancel.IsCancel=true;
                    bool busy=false;
                    var token=lifetime.Token;
                    Action<LanDevice,bool> request=async (selected,wait)=>{
                        if(busy)return;
                        busy=true;
                        state.Text=L.T("lan.working");
                        devices.IsEnabled=false;cancel.Content=L.T("cancel");
                        try{
                            var until=DateTime.UtcNow.AddMinutes(2);
                            LanDevice peer=null;
                            do{
                                token.ThrowIfCancellationRequested();
                                try{peer=await Task.Run(()=>client.Register(selected.Address,selected.port,token),token);}
                                catch(WebException){if(!wait)throw;}
                                if(!wait || (peer!=null && peer.fingerprint==selected.fingerprint))break;
                                peer=null;
                                state.Text=L.T("lan.wait")+" · "+Math.Max(0,(int)(until-DateTime.UtcNow).TotalSeconds)+" s";
                                await Task.Delay(3500,token);
                            }while(DateTime.UtcNow<until);
                            if(peer==null)throw new IOException(L.T("lan.timeout"));
                            token.ThrowIfCancellationRequested();
                            var previous=saved.FirstOrDefault(x=>x.Address==peer.Address && x.port==peer.port);
                            bool trusted=saved.Any(x=>x.fingerprint==peer.fingerprint);
                            if(!trusted || (previous!=null && previous.fingerprint!=peer.fingerprint)){
                                var question=(previous==null?"":L.T("lan.changed")+"\n")+L.T("lan.check")+"\n"+peer+"\n"+peer.fingerprint;
                                if(!Confirm(question,L.T("files.send"),win)){state.Text=L.T("lan.choose");return;}
                            }
                            if(remember.IsChecked==true){
                                saved.RemoveAll(x=>x.fingerprint==peer.fingerprint || (x.Address==peer.Address && x.port==peer.port));
                                saved.Add(peer);store.Write("devices.json",saved);
                            }
                            string secret=pinHost==peer.fingerprint?pin.Password:"";
                            pinHost=peer.fingerprint;
                            pin.Clear();pinRow.Visibility=Visibility.Collapsed;
                            state.Text=L.T("lan.pending");
                            await Task.Run(()=>client.Send(peer,paths,secret,token,msg=>Dispatcher.BeginInvoke(new Action(()=>state.Text=msg))),token);
                        }catch(WebException ex){
                            int code=ex is LanStatusException?((LanStatusException)ex).Code:0;
                            if(code==401){pinRow.Visibility=Visibility.Visible;pin.Focus();}
                            state.Text=code==401?L.T("lan.pin"):code==403?L.T("lan.denied"):code==409?L.T("lan.busy"):ex.Message;
                        }catch(Exception ex){state.Text=ex.Message;}
                        finally{busy=false;devices.IsEnabled=true;cancel.Content=L.T("close");}
                    };
                    Action<LanDevice,bool> add=(device,favorite)=>{
                        if(token.IsCancellationRequested || seen.Count>=80 || !seen.Add(device.Address+":"+device.port))return;
                        var send=Ui.Button((favorite?"★  ":"")+device,()=>request(device,false),true);
                        send.HorizontalContentAlignment=HorizontalAlignment.Left;
                        send.Padding=new Thickness(14,8,14,8);
                        send.Content=new TextBlock{Text=(favorite?"★  ":"")+device,TextTrimming=TextTrimming.CharacterEllipsis,MaxWidth=favorite?220:350};
                        if(favorite)devices.Children.Add(Ui.Row(send,Ui.Button(L.T("lan.wait"),()=>request(device,true))));
                        else devices.Children.Add(send);
                    };
                    foreach(var receiver in receivers)receiver.Registered=d=>Dispatcher.BeginInvoke(new Action(()=>add(d,false)));
                    Action refresh=()=>{
                        devices.Children.Clear();seen.Clear();
                        foreach(var known in saved)add(known,true);
                        if(discovery!=null)discovery.Announce(true);
                    };
                    try{
                        if(!testMode){
                            var ips=await Task.Run(()=>LanDiscovery.Interfaces(false));
                            discovery=new LanDiscovery(LanProtocol.Description(cert,LanProtocol.Port),ips,false,
                                d=>Dispatcher.BeginInvoke(new Action(()=>add(d,false))));
                        }
                    }catch(Exception ex){state.Text=ex.Message;}
                    var manual=Ui.Button(L.T("files.send"),()=>{
                        var parts=address.Text.Trim().Split(':');
                        int port=LanProtocol.Port;
                        if(parts.Length>2 || (parts.Length==2 && !int.TryParse(parts[1],out port))){state.Text=L.T("lan.address");return;}
                        request(new LanDevice{Address=parts[0],port=port},false);
                    },true);
                    var list=new ScrollViewer{Content=devices,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=180};
                    var details=Ui.Stack(address,manual,help);
                    details.Visibility=Visibility.Collapsed;
                    var toggle=Ui.Button(L.T("lan.details")+"  ▾",()=>details.Visibility=details.IsVisible?Visibility.Collapsed:Visibility.Visible);
                    list.Margin=new Thickness(0,10,0,2);
                    var summary=Ui.Text(paths.Length==1?Path.GetFileName(paths[0]):L.T("files.count",paths.Length),14,"Ink",true);
                    summary.TextTrimming=TextTrimming.CharacterEllipsis;
                    win.Content=Ui.Card(Ui.Stack(summary,list,remember,pinRow,
                        new ScrollViewer{Content=state,MaxHeight=90,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,3,0,10)},
                        Ui.Row(Ui.Button(L.T("lan.refresh"),refresh),toggle,cancel),details));
                    refresh();
                    win.ShowDialog();
                }catch(Exception ex){Tell("LocalSend",ex.Message,true);}
                finally{foreach(var receiver in receivers)receiver.Registered=null;lifetime.Cancel();if(discovery!=null)discovery.Dispose();dialogDepth--;}
            }
        }
    }
}
