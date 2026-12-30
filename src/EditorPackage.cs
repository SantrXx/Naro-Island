using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace Naro
{
    internal static class EditorPackage
    {
        internal const long Download=232582994+5824607;
        private const string ShareXHash="52C398B3FC544C5EE37530F6272F52913AEC0EA1DC7666EE50DE2AB78BF0DF4E";
        private const string HostHash="5D89E190BDA6185FB17F7B2A264B57406FAC9A03FDCD079673B853C0F2B49334";
        private const string Archive="https://github.com/ShareX/ShareX/releases/download/v22.5.0/ShareX-22.5.0-portable-x64.zip";
        private const string Host="https://api.nuget.org/v3-flatcontainer/microsoft.netcore.app.host.win-x64/11.0.0/microsoft.netcore.app.host.win-x64.11.0.0.nupkg";
        private static readonly string[] References=("System.Private.CoreLib System.Runtime System.Collections System.Console System.Private.Uri "+
            "System.ComponentModel System.ObjectModel System.ComponentModel.Primitives System.Threading netstandard Avalonia.Base Avalonia.Controls "+
            "Avalonia.Desktop Avalonia.Fonts.Inter Avalonia.Markup.Xaml Avalonia.Themes.Fluent ShareX.Avalonia ShareX.ImageEditor CommunityToolkit.Mvvm SkiaSharp").Split(' ');
        private static string[] Manifest()
        {
            using(var input=new StreamReader(typeof(EditorPackage).Assembly.GetManifestResourceStream("Naro.EditorList")))
                return input.ReadToEnd().Split(new[]{'\n','\r'},StringSplitOptions.RemoveEmptyEntries);
        }
        private static string Destination(string name)
        {
            if(name=="ShareX.runtimeconfig.json")return "NaroEditor.runtimeconfig.json";
            if(name.StartsWith("Languages/ru/"))return Path.Combine("ru",Path.GetFileName(name));
            if(name.StartsWith("Licenses/"))return Path.Combine("Licenses",Path.GetFileName(name));
            if(name!=Path.GetFileName(name))throw new InvalidDataException();
            return name;
        }
        internal static void Remove(string root)
        {
            foreach(var sub in new[]{"ru","Licenses"}){
                string dir=Path.Combine(root,sub);
                if(Directory.Exists(dir) && (File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new IOException(dir);
            }
            foreach(string name in Manifest().Select(Destination).Concat(new[]{"NaroEditor.exe","NaroEditor.dll","NaroEditor.cs","disabled","archive.zip",
                 @"Licenses\apphost-LICENSE.TXT",@"Licenses\apphost-THIRD-PARTY-NOTICES.TXT"}))File.Delete(Path.Combine(root,name));
            foreach(string dir in new[]{Path.Combine(root,"ru"),Path.Combine(root,"Licenses"),root})
                if(Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())Directory.Delete(dir);
        }
        internal static void Build(string dir,CancellationToken cancel,Action<long> report,string offline=null)
        {
            Directory.CreateDirectory(Path.Combine(dir,"Licenses"));Directory.CreateDirectory(Path.Combine(dir,"ru"));
            var zip=Path.Combine(dir,"archive.zip");
            try{
                if(offline==null)EnginePackage.Fetch(Archive,zip,232582994,ShareXHash,cancel,report);
                else{File.Copy(Path.Combine(offline,"sharex.zip"),zip);MediaExtension.Verify(zip,ShareXHash,cancel);}
                using(var files=ZipFile.OpenRead(zip)){
                    foreach(string name in Manifest()){
                        cancel.ThrowIfCancellationRequested();
                        var entry=files.GetEntry(name);
                        if(entry==null || entry.Length>32000000)throw new InvalidDataException(name);
                        entry.ExtractToFile(Path.Combine(dir,Destination(name)),false);
                    }
                }
                File.Delete(zip);
                if(offline==null)EnginePackage.Fetch(Host,zip,5824607,HostHash,cancel,report);
                else{File.Copy(Path.Combine(offline,"apphost.zip"),zip);MediaExtension.Verify(zip,HostHash,cancel);}
                using(var files=ZipFile.OpenRead(zip)){
                    foreach(var name in new[]{"LICENSE.TXT","THIRD-PARTY-NOTICES.TXT"})
                        files.GetEntry(name).ExtractToFile(Path.Combine(dir,"Licenses","apphost-"+name));
                    // Microsoft's apphost template reserves this UTF-8 field for the entry DLL.
                    var entry=files.GetEntry("runtimes/win-x64/native/apphost.exe");
                    byte[] data;
                    using(var reader=new BinaryReader(entry.Open()))data=reader.ReadBytes(72192);
                    int offset=Encoding.ASCII.GetString(data).IndexOf("c3ab8ff13720e8ad9047dd39466b3c8974e592c2fa383d4a3960714caef0c4f2",StringComparison.Ordinal);
                    if(offset<0)throw new InvalidDataException();
                    Array.Clear(data,offset,64);
                    Encoding.UTF8.GetBytes("NaroEditor.dll").CopyTo(data,offset);
                    File.WriteAllBytes(Path.Combine(dir,"NaroEditor.exe"),data);
                }
                File.Delete(zip);
                string source=Path.Combine(dir,"NaroEditor.cs");
                using(var input=typeof(EditorPackage).Assembly.GetManifestResourceStream("Naro.EditorSource"))
                using(var output=File.Open(source,FileMode.CreateNew,FileAccess.Write))input.CopyTo(output);
                var args=new[]{"/nologo","/noconfig","/nostdlib","/platform:x64","/target:exe","/optimize+","/codepage:65001","/out:"+Path.Combine(dir,"NaroEditor.dll")};
                MediaProcess.Run(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(),"csc.exe"),cancel,
                    args.Concat(References.Select(n=>"/r:"+Path.Combine(dir,n+".dll"))).Concat(new[]{source}).ToArray());
            }catch{Remove(dir);throw;}
        }
    }

    internal sealed partial class NaroWindow
    {
        private async Task RunEditor(string path,EnginePackage engine)
        {
            if(!await EnsurePackage(engine))return;
            string directory=EditorFolder();
            Directory.CreateDirectory(directory);
            string copy=FileOperations.Unique(Path.Combine(directory,Path.GetFileNameWithoutExtension(path)+" - Naro"+Path.GetExtension(path)),File.Exists);
            string temp=Path.Combine(directory,Guid.NewGuid().ToString("N")+".partial");
            string language=L.Language;
            DateTime? unedited=null;
            try{
                await Task.Run(()=>{
                    File.Copy(path,copy,false);
                    unedited=File.GetLastWriteTimeUtc(copy);
                    MediaProcess.Run(engine.At("NaroEditor.exe"),CancellationToken.None,copy,language,temp);
                });
                if(!File.Exists(temp) || quitting)return;
                string result=store.MediaPath(settings,L.T("snapshot"),".png",settings.ShotFolder);
                File.Copy(temp,result,false);
                Result(result,result);
                EditReturn(result);
            }finally{
                if(File.Exists(temp))File.Delete(temp);
                if(unedited.HasValue && File.Exists(copy) && File.GetLastWriteTimeUtc(copy)==unedited.Value)File.Delete(copy);
            }
        }
        private void EditReturn(string path)
        {
            var win=ToolWindow(L.T("files.edit"));
            var view=new BitmapImage();
            view.BeginInit();view.CacheOption=BitmapCacheOption.OnLoad;
            view.DecodePixelWidth=400;view.UriSource=new Uri(path);view.EndInit();
            var save=Ui.Button(L.T("media.save"),()=>Safe(win.Title,()=>{
                var picker=new Microsoft.Win32.SaveFileDialog{FileName=Path.GetFileName(path),Filter="PNG|*.png"};
                if(picker.ShowDialog(win)==true)File.Copy(path,picker.FileName,false);
            }));
            bool send=false;
            win.Content=Ui.Card(Ui.Stack(new Image{Source=view,MaxHeight=280,Stretch=System.Windows.Media.Stretch.Uniform},Ui.Hint(path),
                Ui.Row(Ui.Button(L.T("copy"),async()=>await WriteClipboard(()=>{
                    var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;
                    bitmap.UriSource=new Uri(path);bitmap.EndInit();Clipboard.SetImage(bitmap);
                })),save,Ui.Button(L.T("files.shelf"),()=>{AddFilesToShelf(new[]{path});win.Close();}),
                Ui.Button(L.T("files.send"),()=>{send=true;win.Close();}))));
            dialogDepth++;try{win.ShowDialog();}finally{dialogDepth--;}
            if(send)SendFiles(new[]{path});
        }
    }
}
