using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using NAudio.CoreAudioApi;
namespace Naro {
    internal sealed partial class NaroWindow {
        void Offer(string name,string hint,Action run){
            var title=Ui.Text(name,14,"Accent",true);
            title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;
            var detail=Ui.Text(hint,11,"Muted");detail.TextTrimming=TextTrimming.CharacterEllipsis;detail.TextWrapping=TextWrapping.NoWrap;
            var item=new ListBoxItem{Content=Ui.Stack(title,detail),Tag=run,ToolTip=name};
            System.Windows.Automation.AutomationProperties.SetName(item,name);
            matches.Items.Add(item);
            if(matches.SelectedIndex<0)matches.SelectedIndex=0;
            ResultHeight(matches.Items.Count);
        }
        bool SpecialQuery(string text){
            if(text.StartsWith("/")){
                string command=QuickQuery.Command(text);
                if(command==null){
                    foreach(var example in new[]{L.T("timer.25.min"),L.T("downloads.2"),L.T("mic.off"),L.T("mic.on"),L.T("sound.off"),L.T("sound.on")}){
                        if(example.StartsWith(text,StringComparison.OrdinalIgnoreCase) || text=="/")
                            Offer(example,L.T("enter.to.fill.in.command"),()=>{queryBox.Text=example;queryBox.CaretIndex=example.Length;queryBox.Focus();});
                    }
                    matches.Tag=L.T("try.timer.25.min.downloads.or");
                    return true;
                }
                bool timer=command.StartsWith("timer ");
                string label=timer?L.T("timer.value",ClockText(TimeSpan.FromSeconds(int.Parse(command.Substring(6))),false)):
                    command=="downloads"?L.T("open.downloads"):(command.EndsWith("-off")?L.T("turn.off"):L.T("turn.on"))+(command.StartsWith("mic")?L.T("microphone.2"):L.T("sound.2"));
                Offer(label,timer && (data.TimerDueUtc>0 || data.TimerRemainingTicks>0)?L.T("enter.to.replace.the.current.timer"):L.T("enter.to.run"),()=>RunCommand(command,label));
                return true;
            }
            string value=QuickQuery.Calculate(text);
            if(value==null)return false;
            if(char.IsLetter(value[0])){matches.Tag=value;return true;}
            Offer(value,L.T("enter.to.copy.result"),async()=>{
                if(await WriteClipboard(()=>clipboard.WriteText(value))){
                    CloseFinder(true);Tell(L.T("calculator"),L.T("copied")+value,true);
                }else{matches.Items.Clear();matches.Tag=L.T("the.clipboard.is.busy.try.again");}
            });
            return true;
        }
        void RunCommand(string command,string label){
            try{
                if(command=="downloads"){
                    finderOrigin=IntPtr.Zero;CloseFinder(true);OpenPath(DownloadsDirectory());return;
                }
                if(command.StartsWith("timer ")){
                    int seconds=int.Parse(command.Substring(6));
                    timerInput=(seconds/60)+":"+(seconds%60).ToString("00");
                    data.TimerRemainingTicks=0;data.TimerDueUtc=DateTime.UtcNow.AddSeconds(seconds).Ticks;
                    Changed();SaveWorkspace();RefreshLabels();
                }else{
                    bool mic=command.StartsWith("mic");
                    bool muted=AudioMute(mic?DataFlow.Capture:DataFlow.Render,command.EndsWith("-off"),false);
                    label=(mic?L.T("microphone"):L.T("sound"))+(muted?L.T("off.2"):L.T("on.2"));
                }
                CloseFinder(true);Tell("Naro",label,true);
            }catch(Exception e){matches.Items.Clear();matches.Tag=L.T("command.failed")+e.Message;}
        }
    }
}
