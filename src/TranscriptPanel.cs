using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private void EditTranscript(string path)
        {
            dialogDepth++;
            try{
                if(new FileInfo(path).Length>4*1024*1024){OpenPath(path);return;}
                var win=ToolWindow(L.T("media.transcript")+" · "+Path.GetFileName(path));
                win.Width=Math.Min(SystemParameters.WorkArea.Width*.9,725);
                var edit=Ui.Editor(File.ReadAllText(path,Encoding.UTF8),win.Title,Math.Min(450,SystemParameters.WorkArea.Height*.6));
                var state=Ui.Hint("");
                var save=Ui.Primary(L.T("media.save"),()=>{
                    try{
                        string ext=Path.GetExtension(path);
                        var picker=new Microsoft.Win32.SaveFileDialog{FileName=Path.GetFileName(MediaProcess.Output(path,ext)),Filter=ext+"|*"+ext,
                            InitialDirectory=Path.GetDirectoryName(path),OverwritePrompt=true};
                        if(picker.ShowDialog(win)!=true)return;
                        if(string.Equals(picker.FileName,path,StringComparison.OrdinalIgnoreCase))throw new IOException(L.T("media.save"));
                        File.WriteAllText(picker.FileName,edit.Text,new UTF8Encoding(false));
                        state.Text=picker.FileName;
                    }catch(Exception ex){state.Text=ex.Message;}
                });
                win.Content=Ui.Card(Ui.Stack(edit,state,Ui.Row(save,
                    Ui.Button(L.T("copy"),async()=>await WriteClipboard(()=>clipboard.WriteText(edit.Text))),
                    Ui.Button(L.T("close"),win.Close))));
                win.ShowDialog();
            }finally{dialogDepth--;}
        }
        private async void ObserveEdit(string path,DateTime first)
        {
            try{
                for(int i=0;i<1800 && !quitting;i++){
                    await System.Threading.Tasks.Task.Delay(1000);
                    if(quitting || !File.Exists(path))return;
                    if(first==File.GetLastWriteTimeUtc(path))continue;
                    await System.Threading.Tasks.Task.Delay(500);
                    if(quitting)return;
                    var result=store.MediaPath(settings,L.T("snapshot"),Path.GetExtension(path),settings.ShotFolder);
                    await System.Threading.Tasks.Task.Run(()=>File.Copy(path,result,false));
                    if(quitting)return;
                    Result(result,result);
                    Tell("ShareX",L.T("qr.saved")+" · "+Path.GetFileName(result),true,result);
                    return;
                }
            }catch(Exception ex){if(!quitting)Tell("ShareX",ex.Message,true);}
        }
    }
}
