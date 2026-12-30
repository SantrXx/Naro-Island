using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private const string FileKey = "files.";
        private bool overDrop;
        private Button noticeMore;
        private void AttachFileDrop()
        {
            notch.AllowDrop = true;
            DragEventHandler hover = (s,e) => {
                bool wasOver=overDrop;
                overDrop = !expanded && !shelfDragging && dialogDepth==0 &&
                    (e.AllowedEffects & DragDropEffects.Copy)!=0 && e.Data.GetDataPresent(DataFormats.FileDrop);
                e.Effects = overDrop ? DragDropEffects.Copy : DragDropEffects.None;
                if(wasOver!=overDrop) notch.Content = overDrop ? new Border { Background=Ui.Brush("AccentSurface"), CornerRadius=new CornerRadius(8),
                    IsHitTestVisible=false,Padding=new Thickness(10,4,10,4), Child=Ui.Text(L.T("files.drop"),11,"AccentInk",true) } : null;
                e.Handled = true;
            };
            notch.DragEnter += hover;
            notch.DragOver += hover;
            notch.DragLeave += (s,e) => { overDrop=false; DrawJob(); };
            notch.Drop += (s,e) => {
                e.Handled=true;
                e.Effects=DragDropEffects.None;
                bool accepted=overDrop;
                overDrop=false;
                DrawJob();
                if(!accepted) return;
                var paths=e.Data.GetData(DataFormats.FileDrop) as string[];
                if(paths==null || paths.Length==0)return;
                e.Effects=DragDropEffects.Copy;
                Dispatcher.BeginInvoke(new Action(()=>FileMenu(notch,paths)));
            };
        }

        private void ClipActions()
        {
            var clip=recents.SelectedItem as Clip;
            if(clip==null)return;
            FileMenu(recents,clip.Kind=="image" ? new[]{clipboard.ImagePath(clip)} : clip.Files);
        }

        private void NoticeActions()
        {
            var item=activeNotice;
            if(item==null)return;
            FileMenu(noticeMore, new[]{item.FilePath ?? "Naro.png"}, item);
        }

        private static string ShareXPath {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"ShareX","ShareX.exe"); }
        }

        private ContextMenu FileMenu(FrameworkElement anchor, string[] paths, NotchMessage notice=null, bool send=false)
        {
            if(paths==null || paths.Length==0)return null;
            paths=paths.ToArray();
            if(send){ RunFileAction("send",paths,notice); return null; }
            var menu=new ContextMenu { PlacementTarget=anchor, Placement=PlacementMode.Bottom, MinWidth=235, MaxWidth=350 };
            menu.Opened+=(s,e)=>dialogDepth++;
            menu.Closed+=(s,e)=>dialogDepth--;
            var commands=FileOperations.Commands(paths);
            int visible=Math.Min(commands.Length,5);
            Action<bool> render=null;
            render=more=>{
                menu.Items.Clear();
                var label=Ui.Text(paths.Length>1 ? L.T("files.count",paths.Length) : Path.GetFileName(paths[0]),13,"Muted",true);
                label.TextTrimming=TextTrimming.CharacterEllipsis;
                label.MaxWidth=265;
                if(paths.Length==1 && File.Exists(paths[0])){
                    try{label.Text+=" · "+L.T("files.bytes",new FileInfo(paths[0]).Length);}
                    catch(IOException){}catch(UnauthorizedAccessException){}
                }
                menu.Items.Add(new MenuItem{Header=label,IsEnabled=false});
                foreach(var command in more ? commands.Skip(visible).Concat(new[]{"reveal"}) : commands.Take(visible))
                {
                    string key=command;
                    bool optional=(key=="compress" || key=="convert") &&
                        (FileOperations.Kind(paths[0])=="image"?!new EnginePackage("image").Ready:SpeechEngine.Probe()==null) ||
                        (key=="transcribe" || key=="subtitles") && (!new EnginePackage(settings.LocalModel).Ready || SpeechEngine.Probe()==null) ||
                        (key=="edit" && !new EnginePackage("editor").Ready && !File.Exists(ShareXPath));
                    string title=L.T(FileKey+(key=="send" && paths.Length>1 ? "together" : key));
                    var entry=new MenuItem{ Header=Ui.Text((optional?"↓  ":"")+title,13,key=="send"?"AccentInk":"Ink",key=="send" || key=="shelf") };
                    entry.Click+=(s,e)=>Dispatcher.BeginInvoke(new Action(()=>RunFileAction(key,paths,notice)));
                    menu.Items.Add(entry);
                }
                if(more && commands.Contains("edit") && File.Exists(ShareXPath)){
                    var external=new MenuItem{Header=Ui.Text(L.T("media.external"))};
                    external.Click+=(s,e)=>Dispatcher.BeginInvoke(new Action(()=>RunFileAction("external",paths,notice)));
                    menu.Items.Add(external);
                }
                {
                    var flip=new MenuItem{Header=Ui.Text(L.T(more?"files.back":"files.more")+"  …",13,"Muted"),StaysOpenOnClick=true};
                    flip.Click+=(s,e)=>Dispatcher.BeginInvoke(new Action(()=>{render(!more); ((MenuItem)menu.Items[1]).Focus();}));
                    menu.Items.Add(flip);
                }
            };
            render(false);
            menu.IsOpen=true;
            return menu;
        }

        private async void RunFileAction(string command,string[] paths,NotchMessage notice)
        {
            try
            {
                if(notice!=null && notice.Kind=="screenshot" && notice==activeNotice &&
                   (command=="ocr" || command=="qr" || command=="shelf")) { ProcessShot(command); return; }
                if(notice!=null && notice.Image!=null && !File.Exists(notice.FilePath) && (command=="edit" || command=="external")){
                    var pathInMemory=Path.Combine(EditorFolder(),Guid.NewGuid().ToString("N")+".png");
                    try{
                        using(var output=File.Open(pathInMemory,FileMode.CreateNew,FileAccess.Write))SaveShotImage(notice.Image,output);
                        await EditFile(pathInMemory,command=="external");
                    }finally{if(File.Exists(pathInMemory))File.Delete(pathInMemory);}
                    return;
                }
                if(notice!=null && notice.Image!=null && !File.Exists(notice.FilePath))
                {
                    if(command=="preview") { PreviewFile(null,notice.Image); return; }
                    if(command!="external" && command!="zip" && command!="edit" && command!="send" && command!="convert" && command!="compress"){Tell(L.T(FileKey+command),L.T("files.missing"),true);return;}
                    var save=new Microsoft.Win32.SaveFileDialog{FileName="Naro.png",Filter="PNG|*.png"};
                    if(!Choose(save))return;
                    using(var file=File.Open(save.FileName,FileMode.CreateNew,FileAccess.Write)) SaveShotImage(notice.Image,file);
                    paths=new[]{save.FileName};
                }
                string path=paths[0];
                var missing=paths.Where(p=>!File.Exists(p) && !Directory.Exists(p)).ToArray();
                if(missing.Length!=0)throw new IOException(L.T("files.unsupported")+" · "+string.Join(", ",missing));
                switch(command)
                {
                    case "convert": case "compress": await ConversionForm(paths,command);break;
                    case "transcribe": case "subtitles": await SpeechForm(path,command=="subtitles");break;
                    case "send": SendFiles(paths); break;
                    case "shelf": AddFilesToShelf(paths); break;
                    case "preview": PreviewFile(path); break;
                    case "reveal":using(Process.Start(NoticeFileCommand(path,true))){} break;
                    case "zip":
                        var dialog=new Microsoft.Win32.SaveFileDialog{Filter="ZIP|*.zip",DefaultExt=".zip",
                            InitialDirectory=Path.GetDirectoryName(path), FileName=Path.GetFileNameWithoutExtension(path)+".zip"};
                        if(!Choose(dialog))return;
                        string target=dialog.FileName;
                        QueueFileJob(L.T("files.zip"), (token,report)=>{
                            FileOperations.Archive(paths,target,token,report);
                            return target;
                        });
                        break;
                    case "external":case "edit":
                        await EditFile(path,command=="external");break;
                    case "ocr": case "qr":
                        var language=settings.OcrLanguage;
                        string result=await Task.Run(()=>ReadShot(new NotchMessage{FilePath=path},command=="qr",language));
                        if(string.IsNullOrWhiteSpace(result))throw new IOException(L.T(command=="qr"?"no.qr.code.found":"no.text.found"));
                        Result(result,null);
                        Navigate("capture",null);
                        Expand(true);
                        break;
                    default: Tell(L.T(FileKey+command),L.T("files.missing"),true); break;
                }
            }
            catch(Exception ex){Tell(L.T(command=="external"?"media.external":FileKey+command),ex.Message,true);}
        }

        private async Task EditFile(string path,bool external)
        {
            var editor=new EnginePackage("editor");
            if(!external && (editor.Ready || !File.Exists(ShareXPath))){
                await RunEditor(path,editor);return;
            }
            var copy=FileOperations.Unique(Path.Combine(EditorFolder(),Path.GetFileName(path)),File.Exists);
            await Task.Run(()=>File.Copy(path,copy,false));
            var originalTime=File.GetLastWriteTimeUtc(copy);
            using(Process.Start(new ProcessStartInfo(ShareXPath,"-ImageEditor "+Platform.Quote(copy)){UseShellExecute=false})){}
            ObserveEdit(copy,originalTime);
            SetStatus(copy);
        }


    }
}
