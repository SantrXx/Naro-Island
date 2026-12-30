using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;
using Windows.Data.Pdf;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private Window fileViewer;
        private bool previewPending;
        private void ChoosePreview()
        {
            if(fileViewer!=null){fileViewer.Activate();return;}
            var picker=new Microsoft.Win32.OpenFileDialog{Title=L.T("preview.title"),DereferenceLinks=false};
            if(Choose(picker))PreviewFile(picker.FileName);
        }

        private void PreviewSelected(IntPtr target)
        {
            if(shelfList!=null && target==handle && shelfList.SelectedItems.Count==1){
                PreviewFile(shelf.PathOf((ShelfItem)shelfList.SelectedItem));return;
            }
            var path=ExplorerSelection(target);
            if(path!=null)PreviewFile(path);
            else ChoosePreview();
        }

        // Read only the active Explorer window. No global interception of Space.
        private static string ExplorerSelection(IntPtr target)
        {
            string path=null;
            try{
                dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                foreach(dynamic window in shell.Windows()){
                    if(new IntPtr((long)window.HWND)!=target)continue;
                    dynamic items=window.Document.SelectedItems();
                    if(items.Count==1)path=items.Item(0).Path;
                    break;
                }
            }catch(Exception){path=null;}
            return !string.IsNullOrEmpty(path) && (File.Exists(path) || Directory.Exists(path))?path:null;
        }

        private static TextBox PreviewText(string value)
        {
            var box=Ui.Editor(value,L.T("files.preview"),double.NaN);
            box.IsReadOnly=true;
            box.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
            return box;
        }

        private static string DocumentText(string path,string kind,string ext)
        {
            if(kind=="folder")
                return PreviewList(Directory.EnumerateFileSystemEntries(path).Select(Path.GetFileName));
            if(ext==".zip" || ext==".docx"){
                using(var zip=ZipFile.OpenRead(path)){
                    if(ext==".zip")return PreviewList(zip.Entries.Select(x=>x.FullName));
                    var part=zip.GetEntry("word/document.xml");
                    if(part==null)throw new InvalidDataException();
                    var text=new StringBuilder();
                    using(var xml=XmlReader.Create(part.Open(),new XmlReaderSettings{
                        DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=8000000,CloseInput=true})){
                        while(text.Length<65536 && xml.Read()){
                            if(xml.NodeType==XmlNodeType.Element && xml.LocalName=="t")
                                text.Append(xml.ReadString());
                            if(xml.NodeType==XmlNodeType.EndElement && xml.LocalName=="p")text.AppendLine();
                        }
                    }
                    return text.Length<65536?text.ToString():text.ToString(0,65536)+"…";
                }
            }
            var buffer=new char[65537];
            using(var reader=File.OpenText(path)){
                int n=reader.ReadBlock(buffer,0,buffer.Length);
                return new string(buffer,0,Math.Min(65536,n))+(n>65536?"…":"");
            }
        }

        private static string PreviewList(System.Collections.Generic.IEnumerable<string> names)
        {
            var text=new StringBuilder();
            int count=0;
            foreach(string name in names){
                if(++count>500 || text.Length+name.Length>65536){text.Append("…");break;}
                text.AppendLine(name);
            }
            return count==0?"—":text.ToString();
        }

        private static Image PreviewImage(BitmapSource image)
        {
            return new Image{Source=image,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly};
        }

        private static FrameworkElement ZoomView(Image image)
        {
            var scroll=new ScrollViewer{Content=image,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,CanContentScroll=false,PanningMode=PanningMode.Both};
            var value=Ui.Text("100%",12,"Muted");
            value.VerticalAlignment=VerticalAlignment.Center;
            double zoom=1;
            Action<double> set=ratio=>{
                zoom=Math.Max(.25,Math.Min(12,ratio));
                image.Width=Math.Max(1,scroll.ActualWidth-20)*zoom;
                image.Height=Math.Max(1,scroll.ActualHeight-20)*zoom;
                value.Text=Math.Round(zoom*100)+"%";
            };
            image.StretchDirection=StretchDirection.Both;
            scroll.SizeChanged+=(s,e)=>set(zoom);
            scroll.PreviewMouseWheel+=(s,e)=>{
                if(Keyboard.Modifiers!=ModifierKeys.Control && zoom>1)return;
                set(zoom*(e.Delta>0?1.25:.8));e.Handled=true;
            };
            var buttons=Ui.Row(Ui.Button("−",()=>set(zoom/1.25)),value,Ui.Button("+",()=>set(zoom*1.25)),
                Ui.Button(L.T("view.fit"),()=>set(1)));
            DockPanel.SetDock(buttons,Dock.Top);
            return new DockPanel{Children={buttons,scroll}};
        }

        private static BitmapImage PreviewBitmap(Stream stream,int width)
        {
            if(width==0 && stream.CanSeek){
                var frame=BitmapFrame.Create(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
                long pixels=(long)frame.PixelWidth*frame.PixelHeight;
                if(pixels>16000000)width=Math.Max(1,(int)(frame.PixelWidth*Math.Sqrt(16000000.0/pixels)));
                stream.Position=0;
            }
            var image=new BitmapImage();
            image.BeginInit();
            image.CacheOption=BitmapCacheOption.OnLoad;
            image.DecodePixelWidth=width;
            image.StreamSource=stream;
            image.EndInit();
            image.Freeze();
            return image;
        }

        private static async Task<BitmapImage> PdfImage(PdfDocument pdf,uint index)
        {
            using(var page=pdf.GetPage(index))
            using(var buffer=new InMemoryRandomAccessStream()){
                double scale=1600.0/Math.Max(page.Size.Width,page.Size.Height);
                var options=new PdfPageRenderOptions{DestinationWidth=(uint)Math.Max(1,page.Size.Width*scale),
                    DestinationHeight=(uint)Math.Max(1,page.Size.Height*scale)};
                await WinRt.WaitAction(page.RenderToStreamAsync(buffer,options));
                buffer.Seek(0);
                using(var reader=new DataReader(buffer.GetInputStreamAt(0))){
                    var image=new byte[checked((int)buffer.Size)];
                    if(await WinRt.Wait<uint>(reader.LoadAsync((uint)image.Length))!=image.Length)throw new EndOfStreamException();
                    reader.ReadBytes(image);
                    using(var input=new MemoryStream(image))return PreviewBitmap(input,0);
                }
            }
        }

        private static async Task ShowPdf(Window win,string path)
        {
            var file=await WinRt.Wait<StorageFile>(StorageFile.GetFileFromPathAsync(path));
            var pdf=await WinRt.Wait<PdfDocument>(PdfDocument.LoadFromFileAsync(file));
            if(!win.IsVisible)return;
            uint index=0;
            var image=PreviewImage(null);
            var position=Ui.Text("");
            var prev=Ui.Button("←",()=>{});
            var next=Ui.Button("→",()=>{});
            var controls=Ui.Row(prev,position,next);
            DockPanel.SetDock(controls,Dock.Bottom);
            win.Content=new DockPanel{Children={controls,ZoomView(image)}};
            Func<Task> draw=async ()=>{
                prev.IsEnabled=next.IsEnabled=false;
                try{
                    image.Source=await PdfImage(pdf,index);
                    position.Text=(index+1)+" / "+pdf.PageCount;
                    prev.IsEnabled=index>0;
                    next.IsEnabled=index+1<pdf.PageCount;
                }catch(Exception e){position.Text=e.Message;}
            };
            prev.Click+=async (s,e)=>{index--;await draw();};
            next.Click+=async (s,e)=>{index++;await draw();};
            await draw();
        }

        private Button QuickLookAction(Window win,string path,QuickPreview.Result connection)
        {
            var package=new EnginePackage("quicklook");
            string label=connection==QuickPreview.Result.Absent?"view.get":
                connection==QuickPreview.Result.Disabled?"ql.enable":"tr.retry";
            return Ui.Primary(L.T(label),async()=>{
                if(previewPending)return;
                win.Close();
                previewPending=true;
                try{
                    if((connection==QuickPreview.Result.Absent || connection==QuickPreview.Result.Disabled) &&
                        !await EnsurePackage(package,true))return;
                }catch(Exception e){Tell("QuickLook",e.Message,true);return;}
                finally{previewPending=false;}
                if(!quitting)PreviewFile(path);
            });
        }
        private string PreviewHelp(QuickPreview.Result connection)
        {
            return L.T(connection==QuickPreview.Result.Denied?"ql.denied":connection==QuickPreview.Result.Busy?"ql.busy":
                connection==QuickPreview.Result.Disabled?"ql.disabled":"files.quicklook");
        }
        private void ShowPlayer(Window win,string path,bool audio,QuickPreview.Result connection)
        {
            var player=new MediaElement{LoadedBehavior=MediaState.Manual,UnloadedBehavior=MediaState.Close,Stretch=Stretch.Uniform};
            bool playing=false;
            Button toggle=null;
            Action pause=()=>{playing=false;player.Pause();toggle.Content="▶";};
            toggle=Ui.Button("▶",()=>{
                if(playing)pause();
                else{playing=true;player.Play();toggle.Content="Ⅱ";}
            },true);
            toggle.ToolTip=L.T("ui.play.or.pause");
            var status=Ui.Hint(Path.GetFileName(path));
            player.MediaOpened+=(s,e)=>{
                if(player.NaturalDuration.HasTimeSpan)
                    status.Text=ClockText(player.NaturalDuration.TimeSpan,false)+"   "+Path.GetFileName(path);
            };
            player.MediaEnded+=(s,e)=>{pause();player.Position=TimeSpan.Zero;};
            player.MediaFailed+=(s,e)=>{toggle.IsEnabled=false;status.Text=PreviewHelp(connection);status.TextWrapping=TextWrapping.Wrap;};
            var seek=new Slider{Minimum=0,Maximum=1,IsMoveToPointEnabled=true,IsEnabled=false,Margin=new Thickness(10,0,10,6)};
            System.Windows.Automation.AutomationProperties.SetName(seek,L.T("view.seek"));
            bool syncing=false;
            var clock=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(120)};
            Action sync=()=>{
                if(!player.NaturalDuration.HasTimeSpan || seek.IsMouseCaptureWithin)return;
                syncing=true;
                var duration=player.NaturalDuration.TimeSpan;
                seek.Maximum=duration.TotalSeconds;seek.IsEnabled=seek.Maximum>0;
                seek.Value=player.Position.TotalSeconds;
                status.Text=ClockText(player.Position,false)+" / "+ClockText(duration,false);
                syncing=false;
            };
            seek.ValueChanged+=(s,e)=>{if(!syncing && seek.IsEnabled)player.Position=TimeSpan.FromSeconds(seek.Value);};
            clock.Tick+=(s,e)=>sync();
            player.MediaOpened+=(s,e)=>sync();
            clock.Start();
            win.Closed+=(s,e)=>clock.Stop();
            var get=QuickLookAction(win,path,connection);
            get.Visibility=Visibility.Collapsed;
            player.MediaFailed+=(s,e)=>{clock.Stop();get.Visibility=Visibility.Visible;win.Height=Math.Max(290,win.Height);};
            var controls=Ui.Stack(Ui.Row(toggle,status,get),seek);
            DockPanel.SetDock(controls,Dock.Bottom);
            if(audio)win.Height=205;
            win.Content=new DockPanel{Children={controls,player}};
            win.Closed+=(s,e)=>player.Close();
            player.Source=new Uri(path,UriKind.Absolute);
            if(!audio){player.ScrubbingEnabled=true;player.Pause();}
            else player.Stop();
        }

        private async void PreviewFile(string path,BitmapSource source=null)
        {
            if(fileViewer!=null){fileViewer.Close();return;}
            ToolDialog win=null;
            var connection=QuickPreview.Result.Absent;
            try{
                string ext=source==null?Path.GetExtension(path).ToLowerInvariant():"";
                string kind=source==null?FileOperations.Kind(path):"image";
                if(source==null && !testMode){
                    if(previewPending)return;
                    previewPending=true;
                    try{connection=await Task.Run(()=>QuickPreview.Toggle(path));}
                    finally{previewPending=false;}
                    if(connection==QuickPreview.Result.Sent || quitting)return;
                    if(connection==QuickPreview.Result.Denied)SetStatus(L.T("ql.denied"));
                }
                win=new ToolDialog{Viewer=true,ResizeMode=ResizeMode.CanResizeWithGrip,MinWidth=360,MinHeight=165,Owner=this,Topmost=true,Title=Path.GetFileName(path)??L.T("snapshot"),
                    Width=Math.Min(860,SystemParameters.WorkArea.Width*.86),Height=Math.Min(620,SystemParameters.WorkArea.Height*.8),
                    WindowStartupLocation=WindowStartupLocation.CenterScreen,Content=Ui.Hint("…")};
                win.PreviewKeyDown+=(s,e)=>{
                    if(e.Key==Key.Escape || e.Key==Key.Space || e.Key==Key.F3){e.Handled=true;win.Close();}
                };
                win.Closed+=(s,e)=>{if(fileViewer==win){dialogDepth--;fileViewer=null;}};
                fileViewer=win;dialogDepth++;
                win.Show();win.Activate();
                if(kind=="image"){
                    if(source==null)source=await Task.Run(()=>{
                        using(var file=File.OpenRead(path))return PreviewBitmap(file,0);
                    });
                    win.Content=ZoomView(PreviewImage(source));
                }
                else if(kind=="audio" || kind=="video")ShowPlayer(win,path,kind=="audio",connection);
                else if(kind=="folder" || new[]{".zip",".docx",".txt",".log",".md",".csv",".srt",".vtt",".json",".ini",
                    ".xml",".html",".htm",".svg",".yaml",".yml",".js",".css",".cs",".ps1",".py",".sql",".ts",".toml",".bat",".cpp",".h",".rs",".go"}.Contains(ext)){
                    var text=await Task.Run(()=>DocumentText(path,kind,ext));
                    win.Content=PreviewText(text);
                }
                else if(ext==".pdf")await ShowPdf(win,path);
                else{
                    var info=new FileInfo(path);
                    win.Content=Ui.Card(Ui.Stack(Ui.Text(info.Name,20,"Ink",true),
                        Ui.Hint(info.Length.ToString("N0",L.Culture)+" B   ·   "+info.LastWriteTime.ToString("g",L.Culture)),
                        Ui.Hint(info.DirectoryName),Ui.Hint(PreviewHelp(connection)),QuickLookAction(win,path,connection)));
                }
            }catch(Exception ex){
                if(win!=null && win.IsVisible)win.Content=Ui.Stack(Ui.Hint(ex.Message+"\n"+PreviewHelp(connection)),
                    QuickLookAction(win,path,connection));
                else if(fileViewer==win){
                    if(win!=null){dialogDepth--;fileViewer=null;}
                    Tell(L.T("files.preview"),ex.Message,true);
                }
            }
        }
    }
}
