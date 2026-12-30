using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private sealed class FileJob
        {
            public string Name, Detail, Result, Error;
            public readonly CancellationTokenSource Stop = new CancellationTokenSource();
            public Func<CancellationToken,Action<string>,string> Work;
            public bool Finished,CopyTranscript;
            public TaskCompletionSource<string> Transcript;
        }
        private readonly List<FileJob> fileJobs=new List<FileJob>();
        private Task fileWorker;
        private Button jobButton;
        private FileJob currentJob;
        private void DrawJob()
        {
            if(overDrop)return;
            var job=currentJob;
            if(expanded || job==null || job.Finished || activeNotice!=null){notch.Content=null;return;}
            var detail=job.Detail??"";
            string caption=detail.Split('·')[0].Trim();
            if(caption.Length>8 || caption=="")caption="…";
            var label=Ui.Text(caption,11,"AccentInk",true);
            label.VerticalAlignment=VerticalAlignment.Center;
            label.TextTrimming=TextTrimming.CharacterEllipsis;
            label.MaxWidth=Math.Max(20,Math.Min(74,notch.Width-50));
            var cancel=Ui.Button("×",()=>{if(!job.Finished)job.Stop.Cancel();});
            cancel.ToolTip=L.T("cancel");cancel.MinHeight=cancel.Height=20;cancel.Width=22;
            cancel.Padding=new Thickness(0);cancel.Margin=new Thickness(5,0,0,0);
            cancel.Focusable=false;
            // Do not bubble the child click to the parent notch button and open the queue.
            cancel.Click+=(sender,e)=>e.Handled=true;
            System.Windows.Automation.AutomationProperties.SetName(cancel,L.T("cancel"));
            var panel=new StackPanel{Orientation=Orientation.Horizontal,Children={label,cancel}};
            notch.Content=new Border{Child=panel,Padding=new Thickness(5,1,3,1),CornerRadius=new CornerRadius(8),
                Background=System.Windows.Media.Brushes.Black,ToolTip=job.Name+" · "+detail};
        }
        private Button JobButton()
        {
            jobButton=Small("\uE896",L.T("files.queue"),ShowJobs);
            jobButton.Visibility=Visibility.Collapsed;
            return jobButton;
        }
        private void QueueFileJob(string name,Func<CancellationToken,Action<string>,string> work,TaskCompletionSource<string> transcript=null,bool copyTranscript=false)
        {
            fileJobs.Add(new FileJob{Name=name,Work=work,Transcript=transcript,CopyTranscript=copyTranscript});
            jobButton.Visibility=Visibility.Visible;
            Reposition();
            if(fileWorker==null || fileWorker.IsCompleted)fileWorker=RunJobs();
        }
        private async Task RunJobs()
        {
            FileJob job;
            while((job=fileJobs.FirstOrDefault(x=>!x.Finished))!=null)
            {
                var current=currentJob=job;
                var clock=Stopwatch.StartNew();
                bool reported=false;
                var token=job.Stop.Token;
                Action<string> progress=detail=>{
                    if(reported && clock.ElapsedMilliseconds<180)return;
                    reported=true;
                    clock.Restart();
                    Dispatcher.BeginInvoke(new Action(()=>{
                        if(current.Finished)return;
                        current.Detail=detail;
                        jobButton.ToolTip=current.Name+" · "+detail;
                        DrawJob();
                        SetStatus((fileJobs.Count(x=>!x.Finished))+" · "+current.Name+" · "+detail);
                    }));
                };
                try
                {
                    DrawJob();
                    jobButton.Content=Ui.Text("…",16,"AccentInk",true);
                    SetStatus(job.Name+" …");
                    string result=await Task.Run(()=>current.Work(token,progress),token);
                    if(job.Transcript!=null)job.Transcript.TrySetResult(result);
                    else{
                        job.Result=result;
                        if(!quitting){
                            string detail=L.T("files.bytes",new FileInfo(result).Length);
                            if(job.CopyTranscript){
                                bool copied=false;
                                try{
                                    if(new FileInfo(result).Length<=4*1024*1024){
                                        var text=await Task.Run(()=>File.ReadAllText(result,System.Text.Encoding.UTF8));
                                        copied=!quitting && await WriteClipboard(()=>clipboard.WriteText(text));
                                    }
                                }catch(Exception){ /* Keep the saved result even when clipboard access fails. */ }
                                detail=L.T(copied?"copied.2":"media.nocopy");
                            }
                            if(!testMode && !quitting)Tell(job.CopyTranscript?"media.run":job.Name,detail+" · "+Path.GetFileName(result),true,result);
                        }
                    }
                }
                catch(OperationCanceledException){job.Error=L.T("cancel");if(job.Transcript!=null)job.Transcript.TrySetCanceled();}
                catch(Exception ex){job.Error=ex.Message;if(job.Transcript!=null)job.Transcript.TrySetException(ex);else if(!quitting && !testMode)Tell(job.Name,job.Error,true);}
                finally
                {
                    job.Finished=true;
                    job.Stop.Dispose();
                    job.Work=null;
                    job.Transcript=null;
                    job.Detail=L.T("files.done");
                    SetStatus(job.Name+" · "+(job.Error??job.Result??job.Detail));
                }
            }
            currentJob=null;
            DrawJob();
            Reposition();
            jobButton.Content=Surface.Glyph("download","AccentInk",16);
            jobButton.ToolTip=L.T("files.queue");

        }
        private async Task StopFileJobs()
        {
            foreach(var job in fileJobs.Where(x=>!x.Finished))job.Stop.Cancel();
            if(fileWorker!=null)await fileWorker;
        }
        private void ShowJobs()
        {
            var menu=new ContextMenu{PlacementTarget=expanded?(FrameworkElement)jobButton:notch,MaxWidth=370};
            menu.Opened+=(s,e)=>dialogDepth++;
            menu.Closed+=(s,e)=>dialogDepth--;
            Action<string,Action> row=(label,action)=>{
                var entry=new MenuItem{Header=Ui.Text(label,13,action==null?"Muted":"Ink"),IsEnabled=action!=null};
                if(action!=null)entry.Click+=(s,e)=>Safe(L.T("files.queue"),action);
                menu.Items.Add(entry);
            };
            foreach(var job in fileJobs.Where(x=>!x.Finished).Concat(fileJobs.Where(x=>x.Finished).Reverse()))
            {
                row(job.Name+" · "+(job.Error??Path.GetFileName(job.Result)??job.Detail??"…"),null);
                if(!job.Finished)row(L.T("cancel"),()=>{if(!job.Finished)job.Stop.Cancel();});
                else if(job.Result!=null)
                {
                    if(new[]{".txt",".srt",".vtt"}.Contains(Path.GetExtension(job.Result)))
                        row(L.T("media.transcript"),()=>EditTranscript(job.Result));
                    row(L.T("open.2"),()=>OpenPath(job.Result));
                    row(L.T("show.in.file.explorer"),()=>{using(Process.Start(NoticeFileCommand(job.Result,true))){}});
                    row(L.T("files.shelf"),()=>AddFilesToShelf(new[]{job.Result}));
                }
            }
            if(fileJobs.Any(x=>x.Finished))row(L.T("files.clearjobs"),()=>{
                fileJobs.RemoveAll(x=>x.Finished);
                if(fileJobs.Count==0){jobButton.Visibility=Visibility.Collapsed;Reposition();}
            });
            menu.IsOpen=true;
        }
    }
}
