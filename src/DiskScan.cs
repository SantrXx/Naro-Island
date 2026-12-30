using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32.SafeHandles;

namespace Naro
{
    internal sealed class DiskNode
    {
        internal string Path;
        internal long Size,Allocated,Direct;
        internal bool Unknown;
        internal DiskNode Parent;
        internal readonly List<DiskNode> Children=new List<DiskNode>();
        internal string Label(long total)
        {
            return (System.IO.Path.GetFileName(Path).Length==0?Path:System.IO.Path.GetFileName(Path))+"   "+
                Format(Size)+"   "+((double)Size/Math.Max(1L,total)).ToString("P1");
        }
        internal static string Format(long bytes)
        {
            double n=bytes;int i=0;
            while(n>=1024 && i<4){i++;n/=1024;}
            return n.ToString("0.##")+" "+new[]{"B","KiB","MiB","GiB","TiB"}[i];
        }
    }

    internal sealed class DiskScan
    {
        [StructLayout(LayoutKind.Sequential)] struct Info
        {
            public uint Attributes,C1,C2,A1,A2,W1,W2,Volume,High,Low,Links,IndexHigh,IndexLow;
        }
        [StructLayout(LayoutKind.Sequential)] struct Standard
        {
            public long Allocated,Length;
            public uint Links,Flags;
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
        static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr security,uint disposition,uint flags,IntPtr template);
        [DllImport("kernel32.dll")] static extern bool GetFileInformationByHandle(SafeFileHandle h,out Info info);
        [DllImport("kernel32.dll")] static extern bool GetFileInformationByHandleEx(SafeFileHandle h,int kind,out Standard result,int bytes);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
        internal static extern bool CreateHardLink(string link,string target,IntPtr security);

        readonly HashSet<Tuple<uint,uint,uint>> seen=new HashSet<Tuple<uint,uint,uint>>();
        internal readonly List<DiskNode> Largest=new List<DiskNode>();
        internal readonly List<string> Examples=new List<string>();
        internal int Skipped;
        internal DiskNode Root;
        void Skip(string path){Skipped++;if(Examples.Count<100)Examples.Add(path);}
        static bool Ignore(FileAttributes a){return ((int)a&(0x400|0x1000|0x40000|0x400000))!=0;}
        void Add(FileSystemInfo item,DiskNode dir)
        {
            if(Ignore(item.Attributes)){Skip(item.FullName);return;}
            if(item is DirectoryInfo){dir.Children.Add(new DiskNode{Parent=dir,Path=item.FullName});return;}
            using(var h=CreateFile(item.FullName,0x80,7,IntPtr.Zero,3,0x00200000,IntPtr.Zero)){
                Info f;Standard s;
                if(h.IsInvalid || !GetFileInformationByHandle(h,out f) || Ignore((FileAttributes)f.Attributes)){
                    Skip(item.FullName);return;
                }
                if(f.Links>1 && !seen.Add(Tuple.Create(f.Volume,f.IndexHigh,f.IndexLow))){Skip(item.FullName);return;}
                long length=((long)f.High<<32)|f.Low;
                dir.Direct+=length;
                dir.Size+=length;
                if(GetFileInformationByHandleEx(h,1,out s,24) && s.Allocated>=0)dir.Allocated+=s.Allocated;
                else dir.Unknown=true;
                if(Largest.Count<50 || length>Largest[49].Size){
                    int i=Largest.FindIndex(x=>x.Size<length);
                    Largest.Insert(i<0?Largest.Count:i,new DiskNode{Path=item.FullName,Size=length});
                    if(Largest.Count>50)Largest.RemoveAt(50);
                }
            }
        }
        static bool Inaccessible(Exception e){return e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException;}
        internal DiskNode Run(string path,CancellationToken cancel,Action<string> progress)
        {
            var clock=Stopwatch.StartNew();
            Root=new DiskNode{Path=new DirectoryInfo(path).FullName};
            var pending=new Stack<DiskNode>();
            pending.Push(Root);
            while(pending.Count>0){
                cancel.ThrowIfCancellationRequested();
                var dir=pending.Pop();
                try{
                    var folder=new DirectoryInfo(dir.Path);
                    if(!folder.Exists || Ignore(folder.Attributes)){Skip(dir.Path);continue;}
                    foreach(var item in folder.EnumerateFileSystemInfos()){
                        cancel.ThrowIfCancellationRequested();
                        if(clock.ElapsedMilliseconds>180){progress(dir.Path);clock.Restart();}
                        try{Add(item,dir);}catch(Exception ex){if(!Inaccessible(ex))throw;Skip(item.FullName);}
                    }
                }catch(Exception ex){if(!Inaccessible(ex))throw;Skip(dir.Path);}
                foreach(var child in dir.Children)pending.Push(child);
                for(var up=dir.Parent;up!=null;up=up.Parent){
                    up.Size+=dir.Size;up.Allocated+=dir.Allocated;up.Unknown|=dir.Unknown;
                }
            }
            return Root;
        }
    }

    internal sealed partial class NaroWindow
    {
        private TreeViewItem DiskTree(DiskNode dir)
        {
            var row=new TreeViewItem{Header=dir.Label(dir.Parent==null?dir.Size:dir.Parent.Size),Tag=dir,Foreground=Ui.Brush("Ink")};
            if(dir.Children.Count>0){
                row.Items.Add("");
                row.Expanded+=(o,e)=>{
                    if(e.OriginalSource!=row || row.Items[0] is TreeViewItem)return;
                    row.Items.Clear();
                    foreach(var child in dir.Children.OrderByDescending(c=>c.Size))row.Items.Add(DiskTree(child));
                };
            }
            return row;
        }
        private void DiskMap(Grid grid,DiskNode[] nodes,int level,Action<DiskNode> select)
        {
            if(nodes.Length==0)return;
            if(nodes.Length==1){
                var node=nodes[0];
                var label=Ui.Text(node.Label(node.Parent.Size),12,"Ink",true);
                label.TextTrimming=TextTrimming.CharacterEllipsis;
                var tile=new Border{Margin=new Thickness(1),Padding=new Thickness(4),Child=label,ClipToBounds=true,
                    Background=new SolidColorBrush(Color.FromArgb((byte)(45+level*14),65,151,215)),
                    ToolTip=node.Path+"\n"+DiskNode.Format(node.Size),Cursor=System.Windows.Input.Cursors.Hand};
                tile.MouseLeftButtonUp+=(o,e)=>select(node);
                grid.Children.Add(tile);return;
            }
            long total=nodes.Sum(n=>n.Size),left=nodes[0].Size;
            int k=1;
            while(k<nodes.Length-1 && left<total/2)left+=nodes[k++].Size;
            for(int i=0;i<2;i++){
                var child=new Grid{ClipToBounds=true};
                var weight=new GridLength((double)(i==0?left:total-left)/total,GridUnitType.Star);
                if(level%2==0){grid.ColumnDefinitions.Add(new ColumnDefinition{Width=weight});Grid.SetColumn(child,i);}
                else{grid.RowDefinitions.Add(new RowDefinition{Height=weight});Grid.SetRow(child,i);}
                grid.Children.Add(child);
                DiskMap(child,i==0?nodes.Take(k).ToArray():nodes.Skip(k).ToArray(),level+1,select);
            }
        }
        private void DiskWindow()
        {
            var win=ToolWindow(L.T("win.disk"));win.SizeToContent=SizeToContent.Manual;
            win.Width=Math.Min(SystemParameters.WorkArea.Width*.92,1040);win.Height=690;
            var path=Ui.Entry(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),L.T("choose.folder"),260);
            var pick=Ui.Button(L.T("choose.folder"),()=>{
                using(var d=new System.Windows.Forms.FolderBrowserDialog{ShowNewFolderButton=false,SelectedPath=path.Text}){
                    if(d.ShowDialog()==System.Windows.Forms.DialogResult.OK)path.Text=d.SelectedPath;
                }
            });
            var scan=Ui.Button(L.T("win.scan"),()=>{},true);
            CancellationTokenSource running=null;
            var stop=Ui.Button(L.T("stop"),()=>{if(running!=null)running.Cancel();});stop.IsEnabled=false;
            win.Closed+=(o,e)=>{if(running!=null)running.Cancel();};
            var status=Ui.Hint("");status.TextTrimming=TextTrimming.CharacterEllipsis;
            var tree=new TreeView{Background=Ui.Brush("Background"),BorderThickness=new Thickness(0)};
            var largest=new ListBox();
            var map=new Grid{ClipToBounds=true};
            var title=Ui.Text("",13,"Ink",true);title.TextTrimming=TextTrimming.CharacterEllipsis;
            DiskNode current=null;
            Action<string> show=p=>Safe(L.T("win.disk"),()=>{using(Process.Start(NoticeFileCommand(p,true))){}});
            Action<DiskNode> visit=null;
            visit=dir=>{
                current=dir;
                map.Children.Clear();map.ColumnDefinitions.Clear();map.RowDefinitions.Clear();
                title.Text=dir.Path+"   "+L.T("win.logical")+" "+DiskNode.Format(dir.Size)+"   "+
                    L.T("win.allocated")+" "+(dir.Unknown?"—":DiskNode.Format(dir.Allocated));
                title.ToolTip=title.Text;
                var nodes=dir.Children.Where(n=>n.Size>0).OrderByDescending(n=>n.Size).Take(100).ToList();
                long extra=dir.Size-nodes.Sum(n=>n.Size);
                if(extra>0)nodes.Add(new DiskNode{Parent=dir,Path=L.T("win.remainder"),Size=extra});
                DiskMap(map,nodes.ToArray(),0,n=>{if(n.Path==L.T("win.remainder"))show(dir.Path);else visit(n);});
            };
            tree.SelectedItemChanged+=(o,e)=>{var row=e.NewValue as TreeViewItem;if(row!=null)visit((DiskNode)row.Tag);};
            largest.MouseDoubleClick+=(o,e)=>{var row=largest.SelectedItem as ListBoxItem;if(row!=null)show((string)row.Tag);};
            var top=Ui.Stack(Ui.Row(path,pick,scan,stop),status,Ui.Row(
                Ui.Button("↑",()=>{if(current!=null && current.Parent!=null)visit(current.Parent);}),
                Ui.Button(L.T("show.in.file.explorer"),()=>{if(current!=null)show(current.Path);}),Ui.Text(L.T("win.map"))),title);
            var pane=new DockPanel{Margin=new Thickness(12)};
            DockPanel.SetDock(top,Dock.Top);pane.Children.Add(top);
            var left=new Grid{Width=Math.Min(350,win.Width*.39)};
            left.RowDefinitions.Add(new RowDefinition());left.RowDefinitions.Add(new RowDefinition());
            var lower=new DockPanel();
            var label=Ui.Hint(L.T("win.big"));DockPanel.SetDock(label,Dock.Top);
            lower.Children.Add(label);lower.Children.Add(largest);Grid.SetRow(lower,1);
            left.Children.Add(tree);left.Children.Add(lower);
            pane.Children.Add(left);pane.Children.Add(map);win.Content=pane;
            scan.Click+=async (o,e)=>{
                if(running!=null)return;
                using(running=new CancellationTokenSource()){
                    var token=running.Token;var analysis=new DiskScan();var root=path.Text.Trim();
                    path.IsEnabled=pick.IsEnabled=scan.IsEnabled=false;stop.IsEnabled=true;status.Text=root;status.ToolTip=null;
                    try{
                        var result=await Task.Run(()=>analysis.Run(root,token,p=>Dispatcher.BeginInvoke(new Action(()=>{if(running!=null && token==running.Token)status.Text=p;}))));
                        token.ThrowIfCancellationRequested();
                        tree.Items.Clear();largest.Items.Clear();
                        var row=DiskTree(result);tree.Items.Add(row);row.IsSelected=true;row.IsExpanded=true;
                        foreach(var file in analysis.Largest)largest.Items.Add(new ListBoxItem{Content=file.Label(result.Size),ToolTip=file.Path,Tag=file.Path});
                        status.Text=L.T("win.skip",analysis.Skipped);status.ToolTip=string.Join("\n",analysis.Examples);
                    }catch(OperationCanceledException){status.Text=L.T("stop");}
                    catch(Exception ex){status.Text=ex.Message;}
                    finally{path.IsEnabled=pick.IsEnabled=scan.IsEnabled=true;stop.IsEnabled=false;}
                }
                running=null;
            };
            dialogDepth++;try{win.ShowDialog();}finally{dialogDepth--;}
        }
    }
}
