using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Naro
{
    internal sealed partial class PreferencesWindow
    {
        private StackPanel ExtensionsPage()
        {
            var media=MediaExtension.Shared;
            var description=Ui.Hint(L.T("ext.ffinfo")+"\n"+media.Root);
            description.TextWrapping=TextWrapping.Wrap;
            var state=Ui.Hint("");
            state.TextWrapping=TextWrapping.Wrap;
            var bar=new ProgressBar{Minimum=0,Maximum=100,Height=5,Visibility=Visibility.Collapsed,Margin=new Thickness(0,5,0,10)};
            var buttons=Ui.Row();
            var card=Section("FFmpeg  "+MediaExtension.Version,description,state,bar,buttons);
            if(ScreenRecorder.ExternalEncoder()!=null)card.Children.Add(Ui.Hint(L.T("ext.external")));
            CancellationTokenSource running=null;
            Closing+=(s,e)=>{if(running!=null){running.Cancel();e.Cancel=true;}};
            Action<string> refresh=null;
            Action<bool> start=async test=>{
                if(running!=null)return;
                using(var cancel=running=new CancellationTokenSource())
                {
                    buttons.Children.Clear();
                    buttons.Children.Add(Ui.Button(L.T("cancel"),cancel.Cancel));
                    bar.Visibility=Visibility.Visible;
                    bar.IsIndeterminate=test;
                    bar.Value=0;
                    string result=null;
                    try{
                        if(test){
                            var ms=await Task.Run(()=>media.Benchmark(cancel.Token));
                            result=L.T("ext.elapsed",ms);
                        }else{
                            var progress=new Progress<int>(value=>{
                                if(running!=cancel)return;
                                bar.Value=value;state.Text="FFmpeg · "+value+"%";
                            });
                            await media.Install(progress,cancel.Token);
                        }
                    }catch(Exception ex){result=cancel.IsCancellationRequested ? L.T("cancel") : ex.Message;}
                    finally{bar.Visibility=Visibility.Collapsed;running=null;refresh(result);}
                }
            };
            refresh=message=>{
                buttons.Children.Clear();
                Action<string,Action> add=(title,run)=>buttons.Children.Add(Ui.Button(title,()=>{
                    try{run();}catch(Exception ex){state.Text=ex.Message;}
                }));
                try{
                    bool installed=media.Installed;
                    state.Text=(installed ? media.InstalledVersion+" · "+L.T(media.Enabled?"ext.installed":"ext.inactive") : L.T("ext.absent"))
                        +(message==null?"":"\n"+message);
                    if(!installed || media.InstalledVersion!=MediaExtension.Version)
                        add(L.T(installed?"ext.update":message==null?"ext.install":"ext.retry"),()=>start(false));
                    if(installed){
                        add(L.T(media.Enabled?"ext.disable":"ext.enable"),()=>{media.Enable(!media.Enabled);refresh(null);});
                        if(media.Enabled)add(L.T("ext.test"),()=>start(true));
                        add(L.T("ext.remove"),()=>{media.Remove();refresh(null);});
                    }
                }catch(Exception ex){state.Text=ex.Message;add(L.T("ext.retry"),()=>start(false));}
            };
            refresh(null);
            card.Children.Add(EngineCard("quicklook"));
            card.Children.Add(EngineCard("image"));
            card.Children.Add(EngineCard("editor"));
            card.Children.Add(EngineCard("sensors"));
            return card;
        }
    }

    internal sealed partial class NaroWindow
    {
        private async Task<bool> EnsureEncoder(bool requireProbe=false)
        {
            if(ScreenRecorder.EncoderPath()!=null && (!requireProbe || SpeechEngine.Probe()!=null))return true;
            if(MediaExtension.Shared.Installed){
                if(!Confirm("FFmpeg · "+L.T("ext.enable")+"?"))return false;
                MediaExtension.Shared.Enable(true);
                return true;
            }
            if(!Confirm(L.T("ext.ask"),L.T("ext.resume")))return false;
            using(var cancel=new CancellationTokenSource()){
                var bar=new ProgressBar{Height=7,Minimum=0,Maximum=100,Margin=new Thickness(0,8,0,12)};
                var window=new ToolDialog{Owner=this,Width=340,SizeToContent=SizeToContent.Height,Title="FFmpeg",
                    WindowStartupLocation=WindowStartupLocation.CenterOwner,
                    Content=Ui.Card(Ui.Stack(Ui.Text("FFmpeg "+MediaExtension.Version),bar,Ui.Button(L.T("cancel"),cancel.Cancel)))};
                bool finished=false;
                window.Closing+=(s,e)=>{if(!finished){e.Cancel=true;cancel.Cancel();}};
                dialogDepth++;
                try{
                    window.Show();
                    await MediaExtension.Shared.Install(new Progress<int>(v=>bar.Value=v),cancel.Token);
                    return true;
                }catch(Exception ex){if(!cancel.IsCancellationRequested)Tell(L.T("ext.failed"),ex.Message,true);return false;}
                finally{finished=true;window.Close();dialogDepth--;}
            }
        }
    }
}
