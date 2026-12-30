using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        internal sealed class ReleaseInfo
        {
            public string tag_name{get;set;}
            public bool prerelease{get;set;}
            public bool draft{get;set;}
            public Asset[] assets{get;set;}
        }
        internal sealed class Asset
        {
            public string name{get;set;}
            public string digest{get;set;}
            public long size{get;set;}
            internal string Version,Url;
        }
        private const string Releases="https://github.com/SantrXx/Naro-Island/releases";
        private Asset update;
        private bool checking,updating;
        private string announced;
        internal static Asset ReadRelease(string json)
        {
            var entry=new JavaScriptSerializer().Deserialize<ReleaseInfo>(json);
            if(entry.draft || entry.prerelease)return null;
            var tag=entry.tag_name;
            if(!System.Text.RegularExpressions.Regex.IsMatch(tag,@"^[vV]?\d+\.\d+(\.\d+){0,2}\z"))throw new InvalidDataException();
            var version=tag.TrimStart('v','V');
            Func<string,Version> normal=s=>{
                var v=new Version(s);
                return new Version(v.Major,v.Minor,Math.Max(v.Build,0),Math.Max(v.Revision,0));
            };
            if(normal(version)<=normal(Program.Version))return null;
            var asset=entry.assets.SingleOrDefault(a=>a.name=="Naro-win10-x64.zip");
            if(asset==null || asset.size<=0 || asset.size>67108864 ||
                !System.Text.RegularExpressions.Regex.IsMatch(asset.digest??"",@"^sha256:[a-fA-F0-9]{64}\z"))throw new InvalidDataException("Naro-win10-x64.zip · SHA-256");
            asset.Version=version;asset.Url=Releases+"/download/"+tag+"/"+asset.name;
            return asset;
        }

        private async void AutomaticUpdates()
        {
            if(testMode)return;
            await Task.Delay(15000);
            while(!quitting){
                if(!settings.DisableUpdates && !checking && !updating)await CheckUpdate(false);
                await Task.Delay(TimeSpan.FromHours(12));
            }
        }

        internal async Task CheckUpdate(bool interactive)
        {
            if(checking || updating || quitting)return;
            checking=true;
            string error=null;
            try{
                using(var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false})){
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("Naro/"+Program.Version);
                    http.Timeout=TimeSpan.FromSeconds(15);
                    http.MaxResponseContentBufferSize=1024*1024;
                    update=ReadRelease(await http.GetStringAsync("https://api.github.com/repos/SantrXx/Naro-Island/releases/latest"));
                }
            }catch(Exception e){error=e.Message;}
            finally{checking=false;}
            if(quitting)return;
            if(interactive)UpdateDialog(error);
            else if(error==null && update!=null && announced!=update.Version){
                while(!quitting && !settings.DisableUpdates && (settings.Quiet || overlayHidden || dialogDepth!=0))
                    await Task.Delay(TimeSpan.FromSeconds(15));
                if(!quitting && !settings.DisableUpdates && update!=null){
                    announced=update.Version;
                    EnqueueNotice("up.title",L.T("up.tap",update.Version));
                }
            }
        }

        private bool CanReplace()
        {
            return !quitting && !dirty && !capturing && video==null && voice==null && !voiceProcessing &&
                !receivers.Any(r=>r.Busy) && !shelfBusy && !shotBusy && !pinningShot && !fileJobs.Any(j=>!j.Finished);
        }

        private void UpdateDialog(string error=null)
        {
            if(dialogDepth>0 || quitting || updating)return;
            var item=update;
            var window=ToolWindow(L.T("up.check"));
            var status=Ui.Hint(error??(item==null?L.T("up.current"):L.T("up.hint",item.Version,item.size/1e6)));
            status.TextWrapping=TextWrapping.Wrap;
            var bar=new ProgressBar{Maximum=100,Height=6,Visibility=Visibility.Collapsed,Margin=new Thickness(0,8,0,10)};
            var actions=Ui.Row();
            var install=Ui.Primary(L.T("up.run"),()=>{});
            var releases=Ui.Button(L.T("up.manual"),()=>OpenPath(Releases));
            if(item!=null && error==null)actions.Children.Add(install);
            actions.Children.Add(releases);
            window.Content=Ui.Card(Ui.Stack(Ui.Text("Naro  "+Program.Version,18,"AccentInk",true),status,bar,actions));
            var stop=new CancellationTokenSource();
            window.Closing+=(s,e)=>{if(updating){stop.Cancel();e.Cancel=true;}};
            bool restart=false;
            install.Click+=async(s,e)=>{
                SaveWorkspace();
                if(!CanReplace() || dialogDepth!=1){status.Text=L.T("up.stop");return;}
                updating=true;bar.Visibility=Visibility.Visible;
                actions.Children.Clear();actions.Children.Add(Ui.Button(L.T("cancel"),stop.Cancel));
                var root=AppDomain.CurrentDomain.BaseDirectory;
                var stage=Path.Combine(root,".naro-update-"+Guid.NewGuid().ToString("N"));
                try{
                    IProgress<int> progress=new Progress<int>(v=>bar.Value=v);
                    await Task.Run(()=>{
                        if(new DriveInfo(Path.GetPathRoot(root)).AvailableFreeSpace<item.size+134217728)throw new IOException(L.T("ext.space"));
                        Directory.CreateDirectory(stage);
                        var archive=Path.Combine(stage,"package.zip");
                        long done=0;
                        EnginePackage.Fetch(item.Url,archive,item.size,item.digest.Substring(7),stop.Token,
                            n=>progress.Report((int)((done+=n)*95/item.size)));
                        Portable.Extract(archive,stage,item.Version,stop.Token);
                        File.Delete(archive);
                        using(var src=Assembly.GetExecutingAssembly().GetManifestResourceStream("Naro.Updater"))
                        using(var dst=File.Open(Path.Combine(stage,"Apply.exe"),FileMode.CreateNew,FileAccess.Write))src.CopyTo(dst);
                    });
                    stop.Token.ThrowIfCancellationRequested();
                    SaveWorkspace();
                    if(!CanReplace() || dialogDepth!=1)throw new IOException(L.T("up.stop"));
                    using(Process.Start(new ProcessStartInfo(Path.Combine(stage,"Apply.exe"),Process.GetCurrentProcess().Id+" "+L.Language){
                        UseShellExecute=false,WorkingDirectory=stage})){}
                    restart=true;
                }catch(Exception ex){
                    status.Text=ex.Message;
                    try{
                        if(Directory.Exists(stage)){
                            foreach(string file in Portable.Files.Concat(new[]{"Apply.exe","package.zip"}))File.Delete(Path.Combine(stage,file));
                            Directory.Delete(stage);
                        }
                    }catch(Exception){}
                }finally{updating=false;}
                if(restart || stop.IsCancellationRequested)window.Close();
                else{bar.Visibility=Visibility.Collapsed;actions.Children.Clear();actions.Children.Add(install);actions.Children.Add(releases);}
            };
            dialogDepth++;
            try{window.ShowDialog();}finally{dialogDepth--;stop.Dispose();}
            if(restart)QuitAfterUpdate();
        }
        private async void QuitAfterUpdate()
        {
            await Quit();
        }
    }
}
