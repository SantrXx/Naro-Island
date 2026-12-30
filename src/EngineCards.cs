using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Naro
{
    internal sealed partial class PreferencesWindow
    {
        private CheckBox localSpeech;
        private readonly ComboBox localModel=new ComboBox();
        private StackPanel SpeechOptions(Settings settings)
        {
            localSpeech=Check(L.T("media.pc"),settings.LocalSpeech);
            localModel.ItemsSource=new[]{"tiny","base","small","TinyASR"};
            localModel.SelectedIndex=settings.LocalModel=="TinyASR"?3:settings.LocalModel=="tiny"?0:settings.LocalModel=="small"?2:1;
            var section=Ui.Stack(localSpeech,Field(L.T("media.model"),localModel));
            var holder=new ContentControl();
            Action show=()=>holder.Content=EngineCard((string)localModel.SelectedItem);
            localModel.SelectionChanged+=(s,e)=>show();
            show();section.Children.Add(holder);
            return section;
        }
        private UIElement EngineCard(string name)
        {
            var engine=new EnginePackage(name);
            if(name=="quicklook" && !engine.Installed){
                string external=QuickPreview.InstalledPath(engine);
                if(external!=null){
                    var description=Ui.Hint(L.T("ql.external")+"\n"+external);
                    description.TextWrapping=TextWrapping.Wrap;
                    return Ui.Stack(Ui.Text("QuickLook",15,"Ink",true),description);
                }
            }
            bool speech=name!="quicklook" && name!="image" && name!="editor" && name!="sensors";
            var details=Ui.Hint(L.T(name=="quicklook"?"ql.info":engine.Telegram?"tiny.info":speech?"media.info":name=="sensors"?"hud.sensorinfo":name=="editor"?"media.editor":"media.image")+"\n"+L.T("media.download",engine.Download/1000000.0,engine.InstalledSize/1000000.0)+
                "\n"+engine.Root);
            details.TextWrapping=TextWrapping.Wrap;
            if(speech && !engine.Telegram)details.Text+="\n"+L.T("media.memory",name=="tiny"?273:name=="base"?388:852);
            var state=Ui.Hint("");state.TextWrapping=TextWrapping.Wrap;
            var actions=Ui.Row();
            var card=Ui.Stack(Ui.Text(engine.Name,15,"Ink",true),details,state,actions);
            card.Margin=new Thickness(0,14,0,10);
            Action redraw=null;
            Action<bool> start=async test=>{
                bool repair=!test && engine.Installed;
                if(repair && MessageBox.Show(this,L.T("ext.repairhint"),engine.Name,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                string clip=null;
                if(test){
                    var picker=new Microsoft.Win32.OpenFileDialog{Filter="WAV|*.wav"};
                    if(picker.ShowDialog(this)!=true)return;
                    clip=picker.FileName;
                }
                using(var stop=new CancellationTokenSource()){
                    System.ComponentModel.CancelEventHandler block=(s,e)=>{stop.Cancel();e.Cancel=true;};
                    Closing+=block;
                    localModel.IsEnabled=false;
                    actions.Children.Clear();
                    actions.Children.Add(Ui.Button(L.T("cancel"),stop.Cancel));
                    string message="";
                    try{
                        var progress=new Progress<int>(v=>state.Text=v+"%");
                        if(!test){
                            await Task.Run(()=>engine.Refresh(stop.Token,v=>((IProgress<int>)progress).Report(v)));
                            if(speech && !repair)localSpeech.IsChecked=true;
                        }else{
                            var clock=Stopwatch.StartNew();
                            var lang=voiceLanguage.Text;
                            string text=await Task.Run(()=>SpeechEngine.Recognize(engine,clip,engine.Telegram?lang:"auto",-1,"txt",stop.Token,x=>{},false));
                            message=L.T("media.took",clock.ElapsedMilliseconds)+" · "+text.Substring(0,Math.Min(text.Length,180));
                        }
                    }catch(Exception ex){message=stop.IsCancellationRequested?L.T("cancel"):ex.Message;}
                    finally{Closing-=block;localModel.IsEnabled=true;redraw();state.Text+=" "+message;}
                }
            };
            redraw=()=>{
                actions.Children.Clear();
                state.Text=L.T(engine.Ready?"ext.installed":engine.Installed?"ext.inactive":"ext.absent");
                if(!engine.Installed)actions.Children.Add(Ui.Button(L.T(speech?"media.local":"ext.install"),()=>start(false)));
                else{
                    actions.Children.Add(Ui.Button(L.T(engine.Ready?"ext.disable":"ext.enable"),()=>{
                        try{engine.Enable(!engine.Ready);redraw();}catch(Exception ex){state.Text=ex.Message;}
                    }));
                    actions.Children.Add(Ui.Button(L.T("ext.repair"),()=>start(false)));
                    if(speech && engine.Ready)actions.Children.Add(Ui.Button(L.T("media.test"),()=>start(true)));
                    actions.Children.Add(Ui.Button(L.T("ext.remove"),()=>{
                        try{engine.Remove();redraw();}catch(Exception ex){state.Text=ex.Message;}
                    }));
                }
            };
            redraw();return card;
        }
    }

    internal sealed partial class NaroWindow
    {
        private async Task<bool> EnsurePackage(EnginePackage package,bool confirmed=false)
        {
            if(package.Ready)return true;
            if(package.Installed){
                if(!confirmed && !Confirm(package.Name+" · "+L.T("ext.enable")+"?"))return false;
                package.Enable(true);return true;
            }
            if(!confirmed && !Confirm(package.Name+"\n"+L.T("media.download",package.Download/1000000.0,package.InstalledSize/1000000.0),
                L.T("ext.resume")))return false;
            using(var cancel=new CancellationTokenSource()){
                var bar=new ProgressBar{Maximum=100,Height=8,Margin=new Thickness(0,5,0,8)};
                var win=ToolWindow(package.Name);
                win.Content=Ui.Card(Ui.Stack(bar,Ui.Button(L.T("cancel"),cancel.Cancel)));
                bool done=false;
                win.Closing+=(s,e)=>{if(!done){cancel.Cancel();e.Cancel=true;}};
                dialogDepth++;
                try{
                    win.Show();
                    IProgress<int> progress=new Progress<int>(v=>bar.Value=v);
                    await Task.Run(()=>package.Install(cancel.Token,progress.Report));
                    return true;
                }catch(Exception ex){if(!cancel.IsCancellationRequested)Tell(L.T("ext.failed"),ex.Message,true);return false;}
                finally{done=true;win.Close();dialogDepth--;}
            }
        }
        internal static int TranscriptIndex(int preference,bool subtitles)
        {
            return preference>=1 && preference<=3?preference-1:(subtitles?1:0);
        }
        private async Task SpeechForm(string path,bool subtitles)
        {
            if(!await EnsureEncoder(true))return;
            var engine=new EnginePackage(settings.LocalModel);
            var tracks=await Task.Run(()=>SpeechEngine.Tracks(path,CancellationToken.None).Where(x=>x.codec_type=="audio").ToArray());
            if(tracks.Length==0)throw new IOException(L.T("media.noaudio"));
            string lang=(settings.VoiceLanguage??"").Trim();
            var formats=new[]{"TXT","SRT","VTT"};
            int choice=TranscriptIndex(settings.TranscriptFormat,subtitles);
            int track=tracks[0].index;
            if(settings.AskTranscriptOptions || tracks.Length>1){
                var window=ToolWindow(L.T("media.run"));
                var list=new ComboBox{ItemsSource=tracks,SelectedIndex=0};
                var language=Ui.Entry(lang,L.T("media.language"));
                var format=new ComboBox{ItemsSource=formats,SelectedIndex=choice};
                var start=Ui.Primary(L.T("rec.start"),()=>window.DialogResult=true);
                var options=Ui.Stack(Ui.Hint(L.T("media.language")),language,Ui.Hint(L.T("rec.format")),format);
                if(!settings.AskTranscriptOptions)options.Visibility=Visibility.Collapsed;
                window.Content=Ui.Card(Ui.Stack(Ui.Text(Path.GetFileName(path)),Ui.Hint(L.T("media.track")),list,
                    options,Ui.Row(start,Ui.Button(L.T("cancel"),window.Close))));
                dialogDepth++;
                try{if(window.ShowDialog()!=true)return;}finally{dialogDepth--;}
                lang=language.Text.Trim();
                choice=format.SelectedIndex;
                track=tracks[list.SelectedIndex].index;
            }
            string ext=formats[choice].ToLowerInvariant();
            if(!await EnsurePackage(engine))return;
            QueueFileJob(L.T("media.run"),(token,report)=>SpeechEngine.Recognize(engine,path,lang,track,ext,token,report,true),copyTranscript:true);
        }
    }
}
