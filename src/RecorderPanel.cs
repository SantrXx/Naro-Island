using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using NAudio.CoreAudioApi;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private string SourceDescription()
        {
            return L.T(settings.SoundSource==1?"rec.mic":settings.SoundSource==2?"rec.both":"rec.pc");
        }
        private UIElement RecordingOptions()
        {
            var sound=new CheckBox{Content=L.T("rec.record"),IsChecked=settings.RecordAudio,Margin=new Thickness(0,0,9,0),VerticalAlignment=VerticalAlignment.Center};
            sound.Click+=(s,e)=>Safe(L.T("rec.record"),()=>{
                settings.RecordAudio=sound.IsChecked==true;store.Write("settings.json",settings);
            });
            var sources=Ui.Button(SourceDescription()+"  ▾",()=>{});
            sources.Click+=(s,e)=>Safe(L.T("rec.source"),()=>{
                var menu=new ContextMenu{PlacementTarget=sources};
                menu.Opened+=(a,b)=>dialogDepth++;menu.Closed+=(a,b)=>dialogDepth--;
                for(int i=0;i<3;i++){
                    int choice=i;
                    var item=new MenuItem{Header=Ui.Text(L.T(new[]{"rec.pc","rec.mic","rec.both"}[i])),IsChecked=settings.SoundSource==i};
                    item.Click+=(a,b)=>Safe(L.T("rec.source"),()=>{
                        settings.SoundSource=choice;store.Write("settings.json",settings);sources.Content=SourceDescription()+"  ▾";
                    });
                    menu.Items.Add(item);
                }
                foreach(var flow in new[]{DataFlow.Render,DataFlow.Capture}){
                    bool mic=flow==DataFlow.Capture;
                    menu.Items.Add(new MenuItem{Header=Ui.Text(L.T(mic?"rec.mic":"rec.pc"),12,"Muted",true),IsEnabled=false});
                    string selected;
                    var devices=Endpoints(flow,out selected);
                    devices.Insert(0,new System.Collections.Generic.KeyValuePair<string,string>(null,L.T("rec.device")));
                    foreach(var pair in devices){
                        string id=pair.Key;
                        var item=new MenuItem{Header=Ui.Text(pair.Value),IsChecked=(mic?settings.SoundInput:settings.SoundOutput)==id};
                        item.Click+=(a,b)=>Safe(L.T("rec.source"),()=>{
                            if(mic)settings.SoundInput=id;else settings.SoundOutput=id;
                            store.Write("settings.json",settings);
                        });
                        menu.Items.Add(item);
                    }
                }
                menu.IsOpen=true;
            });
            var recorder=Ui.Button("●  "+L.T("rec.rec"),()=>RecorderWindow(null),true);
            sources.Margin=new Thickness(0);
            recorder.Margin=new Thickness(0);
            var row=new DockPanel{Margin=new Thickness(0,0,0,4)};
            DockPanel.SetDock(recorder,Dock.Right);row.Children.Add(recorder);
            row.Children.Add(Ui.Row(sound,sources));
            return Ui.Card(row,10);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowDisplayAffinity(IntPtr window,uint affinity);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        private static extern IntPtr CreateRoundRectRgn(int x,int y,int right,int bottom,int width,int height);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int SetWindowRgn(IntPtr window,IntPtr region,bool repaint);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr region);
        private void ShowRecorderIndicator(ScreenRecorder screen)
        {
            try{RecorderWindow(screen);}
            catch(Exception e){SetStatus(e.Message);}
        }
        private static void RoundIndicator(Window window)
        {
            var handle=new System.Windows.Interop.WindowInteropHelper(window).Handle;
            if(handle==IntPtr.Zero)return;
            var bounds=Platform.Frame(handle);
            int diameter=(int)Math.Round(42*Platform.GetDpiForWindow(handle)/96.0);
            var region=CreateRoundRectRgn(0,0,bounds.Width+1,bounds.Height+1,diameter,diameter);
            // On success the system takes ownership of the region.
            if(region!=IntPtr.Zero && SetWindowRgn(handle,region,true)==0)DeleteObject(region);
        }
        internal static string EncodeRecording(string wav,string format)
        {
            if(format!="MP3" && format!="FLAC")throw new ArgumentException("Format");
            var target=MediaProcess.Output(wav,"."+format.ToLowerInvariant());
            var temp=Path.Combine(Path.GetDirectoryName(wav),Guid.NewGuid().ToString("N")+Path.GetExtension(target));
            try{
                var args=new System.Collections.Generic.List<string>{"-nostdin","-n","-v","error","-i",wav,"-c:a",format=="MP3"?"libmp3lame":"flac"};
                if(format=="MP3")args.AddRange(new[]{"-b:a","192k"});
                args.Add(temp);
                MediaProcess.Run(ScreenRecorder.EncoderPath(),CancellationToken.None,args.ToArray());
                if(new FileInfo(temp).Length==0)throw new IOException(L.T("rec.error"));
                File.Move(temp,target);
                return target;
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }

        private void RecorderWindow(ScreenRecorder screen)
        {
            var window=new ToolDialog{Title=screen==null?L.T("rec.rec"):L.T("video"),Width=410,Topmost=true,ShowInTaskbar=true,
                SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterScreen};
            var statusText=Ui.Text(SourceDescription(),14,"Ink",true);statusText.TextWrapping=TextWrapping.Wrap;
            var levels=new[]{new ProgressBar(),new ProgressBar()};
            foreach(var level in levels){level.Maximum=1;level.Height=7;level.Margin=new Thickness(0,4,0,13);}
            statusText.Margin=new Thickness(0,0,0,12);
            var clock=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};
            var actions=Ui.Row();
            var format=new ComboBox{Margin=new Thickness(0,0,9,6),ItemsSource=new[]{"WAV","MP3","FLAC"},SelectedIndex=0,Width=95};
            AudioTimeline audio=null;
            bool ending=false;
            clock.Tick+=(s,e)=>{
                var track=screen==null?audio:screen.Audio;
                if(track==null)return;
                statusText.Text="●  "+(track.Mic?L.T("rec.mic")+" · ":"")+track.Elapsed.ToString(@"hh\:mm\:ss");
                for(int i=0;i<2;i++)levels[i].Value=track.Peak(i);
            };
            var stop=Ui.Button(L.T("stop"),()=>{
                if(screen!=null)screen.Stop();else if(audio!=null)audio.Stop();
                ending=true;actions.IsEnabled=false;
            },true);
            var pause=Ui.Button(L.T("rec.pause"),()=>{});
            pause.Click+=(s,e)=>{if(audio!=null){audio.Pause();pause.Content=L.T(audio.Paused?"rec.continue":"rec.pause");}};
            Button start=null;
            start=Ui.Primary(L.T("rec.start"),async()=>{
                try{
                    var selected=(string)format.SelectedItem;
                    start.IsEnabled=format.IsEnabled=false;
                    if(selected!="WAV" && !await EnsureEncoder()){start.IsEnabled=format.IsEnabled=true;return;}
                    if(!window.IsVisible)return;
                    var path=store.MediaPath(settings,L.T("rec.rec"),".wav",settings.RecorderFolder);
                    var active=audio=new AudioTimeline(path,settings);
                    format.IsEnabled=false;
                    actions.Children.Clear();actions.Children.Add(pause);actions.Children.Add(stop);
                    clock.Start();
                    try{await active.Completion;}finally{clock.Stop();audio=null;active.Dispose();}
                    bool fallback=false;
                    if(selected!="WAV"){
                        ending=true;
                        var source=path;
                        try{path=await Task.Run(()=>EncodeRecording(source,selected));}
                        catch(Exception ex){fallback=true;Tell(L.T("rec.fallback"),ex.Message,true,source);}
                        if(!fallback && selected=="MP3"){
                            try{File.Delete(source);}catch(IOException){}catch(UnauthorizedAccessException){}
                        }
                    }
                    foreach(var level in levels)level.Value=0;
                    Result(path,path);
                    statusText.Text=(fallback?L.T("rec.fallback")+" · ":"")+path;
                    actions.Children.Clear();actions.IsEnabled=true;
                    actions.Children.Add(Ui.Button(L.T("rec.listen"),()=>OpenPath(path)));
                    actions.Children.Add(Ui.Button(L.T("files.reveal"),()=>RunFileAction("reveal",new[]{path},null)));
                    actions.Children.Add(Ui.Button(L.T("files.transcribe"),()=>{window.Close();RunFileAction("transcribe",new[]{path},null);}));
                    actions.Children.Add(Ui.Button(L.T("files.send"),()=>{window.Close();SendFiles(new[]{path});}));
                }catch(Exception ex){
                    statusText.Text=ex.Message;
                    actions.IsEnabled=format.IsEnabled=true;
                    actions.Children.Clear();
                    actions.Children.Add(Ui.Button(L.T("close"),window.Close));
                }
                finally{ending=false;}
            });
            if(screen==null){actions.Children.Add(format);actions.Children.Add(start);}
            else{actions.Children.Add(stop);clock.Start();}
            var warning=Ui.Hint(L.T("rec.panelwarn"));warning.Visibility=Visibility.Collapsed;
            window.Content=Ui.Card(Ui.Stack(statusText,warning,Ui.Text(L.T("rec.pc"),11,"Muted"),levels[0],
                Ui.Text(L.T("rec.mic"),11,"Muted"),levels[1],actions));
            window.Closing+=(s,e)=>{
                if(screen!=null)return;
                if(audio!=null || ending){if(audio!=null)audio.Stop();e.Cancel=true;}
            };
            window.Closed+=(s,e)=>clock.Stop();
            if(screen==null){
                dialogDepth++;
                try{window.Owner=this;window.ShowDialog();}finally{dialogDepth--;}
            }else{
                // Per-pixel layered windows can fail display affinity on Windows 10.
                window.AllowsTransparency=false;
                window.Background=Ui.Brush("Background");
                window.ShowActivated=false;
                window.WindowStartupLocation=WindowStartupLocation.Manual;window.Left=SystemParameters.WorkArea.Right-430;window.Top=SystemParameters.WorkArea.Top+20;
                window.SourceInitialized+=(s,e)=>{
                    if(Environment.OSVersion.Version.Build<19041 ||
                        !SetWindowDisplayAffinity(new System.Windows.Interop.WindowInteropHelper(window).Handle,0x11))
                        warning.Visibility=Visibility.Visible;
                };
                window.SizeChanged+=(s,e)=>RoundIndicator(window);
                window.Show();
                RoundIndicator(window);
                screen.Completion.ContinueWith(t=>Dispatcher.BeginInvoke(new Action(()=>{ending=false;if(window.IsVisible)window.Close();})));
            }
        }
    }
}
