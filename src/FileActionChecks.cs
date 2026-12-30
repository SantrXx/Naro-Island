using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        internal async Task CheckFileActions(string directory,StringBuilder report)
        {
            Action<bool,string> check=(ok,name)=>SelfTest.Assert(ok,name,report);
            check(FileOperations.Commands(new[]{"photo.PNG"}).Contains("qr") &&
                FileOperations.Commands(new[]{"clip.MP4"}).Contains("subtitles") &&
                FileOperations.Commands(new[]{"voice.wav"}).Contains("transcribe"),"Media actions by extension");
            check(FileOperations.Commands(new[]{"photo.PNG","file.txt"}).SequenceEqual(new[]{"shelf","send","zip"}) &&
                FileOperations.Commands(new[]{"a.jpg","b.png"}).Contains("convert"), "Mixed and batch image actions");
            var root=Directory.CreateDirectory(Path.Combine(directory,"Проба ZIP")).FullName;
            string sub=Directory.CreateDirectory(Path.Combine(root,"внутри")).FullName;
            var first=Path.Combine(root,"A.txt");
            var second=Path.Combine(sub,"a.txt");
            File.WriteAllText(first,"first");
            File.WriteAllText(second,"second");
            string alias=Path.Combine(root,"alias.txt");
            bool linked=DiskScan.CreateHardLink(alias,first,IntPtr.Zero);
            var disk=new DiskScan();
            disk.Run(root,CancellationToken.None,x=>{});
            check(disk.Root.Size==11 && disk.Largest.Count==2 && disk.Largest.First().Size==6 && disk.Skipped==(linked?1:0),
                "Disk totals, largest files and hard link deduplication (link created="+linked+")");
            if(linked)File.Delete(alias);
            bool diskCancelled=false;
            try{new DiskScan().Run(root,new CancellationToken(true),x=>{});}catch(OperationCanceledException){diskCancelled=true;}
            check(diskCancelled,"Disk scan can stop before enumeration");
            var package=new EnginePackage("image",directory);
            Directory.CreateDirectory(package.Root);
            var prior=package.At("Notice.txt");
            File.WriteAllText(prior,"test");
            try{package.Commit(package.Root+".missing",CancellationToken.None);}catch(IOException){}
            check(File.ReadAllText(prior)=="test","Failed engine replacement restores previous directory");
            package.Remove();
            int before=data.Shelf.Count,depth=dialogDepth;
            var menu=FileMenu(notch,new[]{first,second});
            await Task.Delay(60);
            check(menu.IsOpen && menu.Items.Count>=4 && dialogDepth==depth+1 && data.Shelf.Count==before,
                "Opening the file picker leaves sources and shelf untouched");
            Action more=()=>((System.Windows.Controls.MenuItem)menu.Items[menu.Items.Count-1]).RaiseEvent(
                new System.Windows.RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
            int primary=menu.Items.Count;
            more();await Task.Delay(60);
            check(menu.IsOpen && menu.Items.Count<primary && dialogDepth==depth+1,"Open additional commands in the same file menu");
            more();await Task.Delay(60);
            check(menu.IsOpen && menu.Items.Count==primary && data.Shelf.Count==before,"Back retains selection without copying");
            menu.IsOpen=false;
            for(int i=0;i<20 && dialogDepth!=depth;i++)await Task.Delay(25);
            check(dialogDepth==depth && data.Shelf.Count==before,"Dismiss file actions without a copy");
            var copies=new[]{shelf.Add(first),shelf.Add(second)};
            data.Shelf.InsertRange(0,copies);
            Navigate("work","shelf");UpdateLayout();
            foreach(var item in copies)shelfList.SelectedItems.Add(item);
            var row=(System.Windows.Controls.ListBoxItem)shelfList.ItemContainerGenerator.ContainerFromIndex(1);
            var transfer=ShelfPayload(shelfList.SelectedItems.Cast<ShelfItem>().ToArray());
            check(KeepShelfSelection(shelfList,row,System.Windows.Input.ModifierKeys.None) &&
                !KeepShelfSelection(shelfList,row,System.Windows.Input.ModifierKeys.Control) &&
                ((string[])transfer.GetData(System.Windows.DataFormats.FileDrop)).Select(File.ReadAllText).SequenceEqual(new[]{"first","second"}),
                "Multi-select survives drag press and supplies two file copies to Explorer");
            shelfList.SelectedItems.Remove(copies[1]);
            FindUi<System.Windows.Controls.Button>(content,L.T("files.preview")).RaiseEvent(
                new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            for(int i=0;i<60 && !(fileViewer.Content is System.Windows.Controls.TextBox);i++)await Task.Delay(20);
            check(((System.Windows.Controls.TextBox)fileViewer.Content).Text=="first","Shelf preview button opens the selected copy");
            fileViewer.Close();
            foreach(var item in copies){data.Shelf.Remove(item);shelf.Remove(item);}
            Navigate("home",null);
            var output=Path.Combine(root,"test.zip");
            var paths=new[]{root,first,second};
            FileOperations.Archive(paths,output,CancellationToken.None,x=>{});
            using(var zip=ZipFile.OpenRead(output)){
                var names=zip.Entries.Select(x=>x.FullName).ToArray();
                check(names.Length==6 && names.Contains("Проба ZIP/внутри/a.txt") && names.Contains("a (2).txt") &&
                    names.All(x=>!x.EndsWith(".zip") && !x.EndsWith(".partial")), "Nested archive, duplicate roots and self exclusion");
            }
            PreviewFile(output);
            for(int i=0;i<60 && !(fileViewer.Content is System.Windows.Controls.TextBox);i++)await Task.Delay(20);
            var view=fileViewer.Content as System.Windows.Controls.TextBox;
            check(view!=null && view.IsReadOnly && view.Text.Contains("внутри/a.txt"),"Browse ZIP without extracting files");
            fileViewer.Close();
            bool refused=false;
            try{FileOperations.Archive(paths,first,CancellationToken.None,x=>{});}catch(IOException){refused=true;}
            check(refused && File.ReadAllText(first)=="first" && File.ReadAllText(second)=="second","Archive never replaces originals");
            using(var stop=new CancellationTokenSource()){
                var aborted=Path.Combine(root,"cancel.zip");
                try{FileOperations.Archive(paths,aborted,stop.Token,x=>stop.Cancel());}catch(OperationCanceledException){}
                check(stop.IsCancellationRequested && !File.Exists(aborted) && !Directory.EnumerateFiles(root,"*.partial").Any(),"Archive cancel removes partial output");
            }
            var doc=Path.Combine(root,"Пример.docx");
            using(var zip=ZipFile.Open(doc,ZipArchiveMode.Create))
            using(var writer=new StreamWriter(zip.CreateEntry("word/document.xml").Open()))
                writer.Write("<doc><p><t>Hello</t><t> Naro</t></p></doc>");
            check(DocumentText(doc,"other",".docx").Trim()=="Hello Naro","Read DOCX paragraphs without Office");
            string pdfPath=Path.Combine(root,"Тест PDF.pdf");
            var pdf=new StringBuilder("%PDF-1.4\n");
            var offsets=new StringBuilder();
            int number=0;
            foreach(string body in new[]{"<< /Type /Catalog /Pages 2 0 R >>","<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 160 100] /Resources << >> /Contents 4 0 R >>",
                "<< /Length 18 >>\nstream\n0 0 40 40 re f\n\n\n\nendstream"}){
                offsets.Append(pdf.Length.ToString("D10")+" 00000 n \n");
                pdf.Append(++number+" 0 obj\n"+body+"\nendobj\n");
            }
            int position=pdf.Length;
            pdf.Append("xref\n0 5\n0000000000 65535 f \n"+offsets+"trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n"+position+"\n%%EOF\n");
            File.WriteAllText(pdfPath,pdf.ToString(),Encoding.ASCII);
            PreviewFile(pdfPath);
            System.Windows.Controls.Image pdfPage=null;
            for(int i=0;i<120 && (pdfPage==null || pdfPage.Source==null);i++){
                await Task.Delay(30);
                var panel=fileViewer.Content as System.Windows.Controls.DockPanel;
                if(panel!=null)pdfPage=FindUi<System.Windows.Controls.Image>(panel,"");
            }
            if(pdfPage==null || pdfPage.Source==null)WriteUi(Path.Combine(directory,"preview-error.png"),fileViewer);
            check(pdfPage!=null && pdfPage.Source!=null,"Render PDF page without QuickLook");
            fileViewer.Close();
            int active=0,peak=0,order=0;
            for(int i=1;i<=3;i++){
                int index=i;
                QueueFileJob("check",(token,progress)=>{
                    peak=Math.Max(peak,Interlocked.Increment(ref active));
                    Thread.Sleep(25);
                    order=10*order+index;
                    Interlocked.Decrement(ref active);
                    return output;
                });
            }
            fileJobs[1].Stop.Cancel();
            await fileWorker;
            check(peak==1 && order==13 && fileJobs[1].Error!=null,"One worker, FIFO, skip cancelled item");
            bool opened=expanded;
            var notice=activeNotice;
            activeNotice=null;
            Collapse(false);
            QueueFileJob("cancel",(token,progress)=>{
                token.WaitHandle.WaitOne(2000);token.ThrowIfCancellationRequested();return output;
            });
            var stopButton=FindUi<System.Windows.Controls.Button>(notch,L.T("cancel"));
            if(stopButton!=null)stopButton.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            await fileWorker;
            check(stopButton!=null && fileJobs.Last().Error==L.T("cancel") && !expanded && dialogDepth==depth,"Cancel job from closed notch");
            activeNotice=notice;
            if(opened)Expand(false);
            var priorWrite=clipboard.WriteText;
            try{
                string copied=null;
                clipboard.WriteText=t=>copied=t;
                foreach(string ext in new[]{"txt","srt","vtt"}){
                    var path=Path.Combine(root,"Текст."+ext);
                    string contents="Тест "+ext;
                    File.WriteAllText(path,contents);
                    QueueFileJob("speech",(token,progress)=>path,copyTranscript:true);
                    await fileWorker;
                    check(copied==contents && fileJobs.Last().Result==path,"Copy finished transcript "+ext);
                    PreviewFile(path);
                    for(int i=0;i<60 && fileViewer!=null && !(fileViewer.Content is System.Windows.Controls.TextBox);i++)await Task.Delay(20);
                    check(fileViewer!=null && fileViewer.IsVisible && ((System.Windows.Controls.TextBox)fileViewer.Content).Text==contents,"Preview "+ext);
                    PreviewFile(path);
                    check(fileViewer==null && dialogDepth==depth,"Toggle preview "+ext);
                }
            }finally{clipboard.WriteText=priorWrite;}
            await LanIdentity();
            int originalMode=settings.LanMode;
            settings.LanMode=1;
            store.Write("devices.json",new[]{new LanDevice{Address="127.0.0.1",alias="LocalSend Test",port=53317}});
            foreach(var name in new[]{"qr","recorder","translation","conversion","localsend","transcript"}){
                Exception issue=null;
                bool rendered=false;
                var render=Dispatcher.BeginInvoke(new Action(()=>{
                    var dialog=System.Windows.Application.Current.Windows.OfType<ToolDialog>().FirstOrDefault(d=>d.Owner==this && d.IsVisible);
                    if(dialog==null)return;
                    try{
                        dialog.UpdateLayout();
                        WriteUi(Path.Combine(directory,"tool-"+name+".png"),dialog);
                        rendered=dialog.AllowsTransparency && dialog.WindowStyle==System.Windows.WindowStyle.None &&
                            dialog.ActualWidth>300 && dialog.ActualHeight>90;
                    }catch(Exception e){issue=e;}
                    finally{dialog.Close();}
                }),System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                if(name=="qr")QrWindow("Привет, Naro");
                else if(name=="recorder")RecorderWindow(null);
                else if(name=="translation")TranslationWindow(null);
                else if(name=="localsend")SendFiles(new[]{first});
                else if(name=="transcript"){
                    activeNotice=new NotchMessage{Kind="media.run",FilePath=Path.Combine(root,"Текст.srt")};
                    noticeAction.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                    activeNotice=notice;dismissingNotice=false;
                }
                else{
                    string img=Path.Combine(root,"image.png");
                    using(var bitmap=MakeQr("Naro"))bitmap.Save(img,System.Drawing.Imaging.ImageFormat.Png);
                    await ConversionForm(new[]{img},"convert");
                }
                await render.Task;
                if(issue!=null)throw issue;
                check(rendered && dialogDepth==depth,"Rounded tool window "+name);
            }
            settings.LanMode=originalMode;
            fileJobs.Clear();jobButton.Visibility=System.Windows.Visibility.Collapsed;
        }
    }
}
