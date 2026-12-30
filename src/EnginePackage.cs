using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Naro
{
    internal sealed class EnginePackage
    {
        internal readonly string Name,Root;
        private readonly string model;
        internal readonly long Download,InstalledSize;
        private static readonly string[] Models={"tiny","base","small"};
        private static readonly long[] Sizes={77691713,147951465,487601967};
        private static readonly string[] Hashes={
            "be07e048e1e599ad46341c8d2a135645097a538221678b7acdd1b1919c6e1b21",
            "60ed5bc3dd14eea856493d334349b405782ddcaf0028d4b5df4088345fba2efe",
            "1be3a9b2063867b937e64e2ec7483364a79917e157fa98c5d94b5c1fffea987b"};
        private readonly int index;
        internal EnginePackage(string choice,string parent=null)
        {
            index=Array.IndexOf(Models,choice);
            if(choice=="quicklook"){
                model=choice;Name="QuickLook 4.6.0";
                Root=Path.Combine(parent??Path.GetDirectoryName(MediaExtension.Shared.Root),"quicklook-4.6.0");
                Download=134054742;InstalledSize=306801382;return;
            }
            if(choice=="TinyASR"){
                model=choice;Name="TinyASR · RU / EN / UK";
                Root=Path.Combine(parent??Path.GetDirectoryName(MediaExtension.Shared.Root),"tinyasr-0b8ad96c");
                Download=35337796;InstalledSize=40461808;return;
            }
            if(choice=="sensors"){
                model=choice;Name="LibreHardwareMonitor 0.9.6";
                Root=Path.Combine(parent??Path.GetDirectoryName(MediaExtension.Shared.Root),"sensors-0.9.6");
                Download=6632626;InstalledSize=5057502;return;
            }
            if(choice=="editor"){
                model=choice;Name="ShareX.ImageEditor 22.5.0";
                Root=Path.Combine(parent??Path.GetDirectoryName(MediaExtension.Shared.Root),"editor-22.5.0");
                Download=EditorPackage.Download;InstalledSize=191740156;return;
            }
            if(index<0 && choice!="image")throw new ArgumentException("Model");
            model=choice;
            Name=index<0?"Magick.NET Q8 15.1.2":"whisper.cpp b5907 · "+choice;
            Root=Path.Combine(parent??Path.GetDirectoryName(MediaExtension.Shared.Root),index<0?"magick-15.1.2":"whisper-b5907-"+choice);
            Download=index<0?46268884:9168428+Sizes[index];
            InstalledSize=index<0?28138386:11683328+Sizes[index];
        }
        internal string At(string file){return Path.Combine(Root,file);}
        internal bool Telegram {get{return model=="TinyASR";}}
        internal bool Installed {get{return model=="quicklook"?File.Exists(At("QuickLook.exe")) && File.Exists(At("portable.lock")):Telegram?File.Exists(At("en-ru-uk.tzf")) && File.Exists(At("silero_vad.onnx")):model=="sensors"?File.Exists(At("NaroSensors.exe")) && File.Exists(At("LibreHardwareMonitorLib.dll")):model=="editor"?File.Exists(At("NaroEditor.exe")) && File.Exists(At("NaroEditor.dll")) && File.Exists(At("ShareX.ImageEditor.dll")):index<0?File.Exists(At("Magick.NET-Q8-x64.dll")) && File.Exists(At("Magick.Native-Q8-x64.dll")) && File.Exists(At("Magick.NET.Core.dll")):
            File.Exists(At("whisper-cli.exe")) && File.Exists(At("model.bin")) && File.Exists(At("whisper.dll"));}}
        internal bool Ready {get{return Installed && !File.Exists(At("disabled"));}}
        internal void Enable(bool value){if(value)File.Delete(At("disabled"));else File.WriteAllText(At("disabled"),"");}
        internal void Remove(){
            if(model=="quicklook" && QuickPreview.Running(At("QuickLook.exe")))throw new IOException(L.T("ql.close"));
            RemoveAt(Root);
        }
        private void RemoveAt(string folder)
        {
            if(!Directory.Exists(folder))return;
            if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0)throw new IOException(L.T("symbolic.links.and.online.only.files"));
            if(model=="quicklook"){QuickLookPackage.Remove(folder);return;}
            if(model=="sensors"){SensorPackage.Remove(folder);return;}
            if(model=="editor"){EditorPackage.Remove(folder);return;}
            foreach(string path in Directory.EnumerateFiles(folder)){
                string name=Path.GetFileName(path);
                if(Allowed(name) || name=="disabled" || (index>=0 && name=="model.bin"))File.Delete(path);
            }
            if(!Directory.EnumerateFileSystemEntries(folder).Any())Directory.Delete(folder);
        }
        internal void Commit(string staging,CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            string previous=null;
            if(Directory.Exists(Root)){
                if((File.GetAttributes(Root)&FileAttributes.ReparsePoint)!=0)throw new IOException(L.T("symbolic.links.and.online.only.files"));
                if(model=="sensors")SensorPackage.Stop();
                previous=Root+"."+Guid.NewGuid().ToString("N")+".previous";
                Directory.Move(Root,previous);
            }
            try{
                cancel.ThrowIfCancellationRequested();
                Directory.Move(staging,Root);
            }catch{
                if(previous!=null && !Directory.Exists(Root))Directory.Move(previous,Root);
                throw;
            }
            if(previous!=null)try{RemoveAt(previous);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        private bool Allowed(string name)
        {
            if(Telegram)return name=="silero_vad.onnx" || name=="en-ru-uk.tzf";
            if(index<0)return new[]{"Magick.NET-Q8-x64.dll","Magick.NET.Core.dll","Magick.Native-Q8-x64.dll","Notice.txt","Copyright.txt"}.Contains(name);
            return name=="whisper-cli.exe" || name=="whisper.dll" || name=="ggml.dll" || name=="ggml-base.dll" ||
                new[]{"alderlake","cannonlake","cascadelake","haswell","icelake","sandybridge","skylakex","sse42","x64"}.Any(k=>name=="ggml-cpu-"+k+".dll");
        }
        internal static void Fetch(string url,string path,long size,string hash,CancellationToken cancel,Action<long> progress)
        {
            using(var handler=new HttpClientHandler{AllowAutoRedirect=false})
            using(var client=new HttpClient(handler))
            using(var limit=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
                limit.CancelAfter(TimeSpan.FromMinutes(25));
                var uri=new Uri(url);
                for(int attempts=0;attempts<6;attempts++){
                    if(uri.Scheme!=Uri.UriSchemeHttps)throw new InvalidDataException();
                    using(var response=client.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,limit.Token).GetAwaiter().GetResult()){
                        if((int)response.StatusCode>=300 && (int)response.StatusCode<400){
                            uri=new Uri(uri,response.Headers.Location);continue;
                        }
                        response.EnsureSuccessStatusCode();
                        using(var source=response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                        using(var registration=limit.Token.Register(source.Dispose))
                        using(var dest=File.Open(path,FileMode.CreateNew,FileAccess.Write)){
                            var buffer=new byte[131072];int n;
                            while((n=source.Read(buffer,0,buffer.Length))>0){
                                limit.Token.ThrowIfCancellationRequested();
                                if(dest.Length+n>size)throw new InvalidDataException(L.T("ext.corrupt"));
                                dest.Write(buffer,0,n);progress(n);
                            }
                            if(dest.Length!=size)throw new InvalidDataException(L.T("ext.corrupt"));
                        }
                        MediaExtension.Verify(path,hash.ToUpperInvariant(),cancel);
                        return;
                    }
                }
                throw new IOException(L.T("ext.failed"));
            }
        }
        private void Extract(string archive,string dir,CancellationToken cancel)
        {
            using(var zip=ZipFile.OpenRead(archive)){
                foreach(var entry in zip.Entries){
                    cancel.ThrowIfCancellationRequested();
                    if(!Allowed(entry.Name) || entry.Length>30000000)continue;
                    if(index<0 && entry.FullName!=entry.Name && entry.FullName!="lib/netstandard20/"+entry.Name &&
                        entry.FullName!="runtimes/win-x64/native/"+entry.Name)continue;
                    // Output names come exclusively from the closed list in Allowed.
                    entry.ExtractToFile(Path.Combine(dir,entry.Name),false);
                }
            }
            File.Delete(archive);
        }
        internal void Install(CancellationToken cancel,Action<int> progress)
        {
            if(Installed){Enable(true);return;}
            Refresh(cancel,progress);
        }
        internal void Refresh(CancellationToken cancel,Action<int> progress)
        {
            cancel.ThrowIfCancellationRequested();
            bool disabled=File.Exists(At("disabled"));
            if(model=="quicklook" && Installed && QuickPreview.Running(At("QuickLook.exe")))throw new IOException(L.T("ql.close"));
            if(!Environment.Is64BitProcess || Environment.OSVersion.Version.Build<17763)throw new NotSupportedException(L.T("ext.compat"));
            if(new DriveInfo(Path.GetPathRoot(Root)).AvailableFreeSpace<Download+InstalledSize+4194304)throw new IOException(L.T("ext.space"));
            string dir=Root+"."+Guid.NewGuid().ToString("N")+".pending";
            Directory.CreateDirectory(dir);
            try{
                long total=0;int last=-1;
                Action<long> report=n=>{total+=n;int pct=(int)(total*99/Download);if(pct!=last){progress(pct);last=pct;}};
                string archive=Path.Combine(dir,"engine.zip");
                if(model=="quicklook"){
                    Fetch(QuickLookPackage.Url,archive,Download,QuickLookPackage.Digest,cancel,report);
                    QuickLookPackage.Extract(archive,dir,InstalledSize,cancel);
                    File.Delete(archive);
                }
                else if(Telegram){
                    const string url="https://huggingface.co/TelegramMessenger/TinyASR/resolve/0b8ad96c026b90e3d47e20fa2b3d7b0c87a68239/models/";
                    Action<string,long,long,string> load=(file,size,expanded,hash)=>{
                        Fetch(url+file+".gz",archive,size,hash,cancel,report);
                        using(var input=new GZipStream(File.OpenRead(archive),CompressionMode.Decompress))
                        using(var output=File.Open(Path.Combine(dir,file),FileMode.CreateNew,FileAccess.Write)){
                            byte[] buffer=new byte[65536];int n;
                            while((n=input.Read(buffer,0,buffer.Length))>0){
                                cancel.ThrowIfCancellationRequested();
                                if(output.Length+n>expanded)throw new InvalidDataException();
                                output.Write(buffer,0,n);
                            }
                            if(output.Length!=expanded)throw new InvalidDataException();
                        }
                        File.Delete(archive);
                    };
                    load("en-ru-uk.tzf",33400935,38257705,"5215D4E6C90B9C119F1267862D83833BA5B6EA9C28C5DF4EBEFE4265E26F2F53");
                    load("silero_vad.onnx",1936861,2204103,"4F4FD094F7D05A852D037C5C190C91FD2C0B87047F4F788DA63AD7322E7FBC13");
                }
                else if(model=="sensors")SensorPackage.Build(dir,cancel,report);
                else if(model=="editor")EditorPackage.Build(dir,cancel,report);
                else if(index<0){
                    Fetch("https://api.nuget.org/v3-flatcontainer/magick.net-q8-x64/15.1.2/magick.net-q8-x64.15.1.2.nupkg",archive,43998858,
                        "94A8D738FFE52971BA7CDCD972FBC6837FEBD3CF99E81CF56B15FC60E5616673",cancel,report);
                    Extract(archive,dir,cancel);
                    Fetch("https://api.nuget.org/v3-flatcontainer/magick.net.core/15.1.2/magick.net.core.15.1.2.nupkg",archive,2270026,
                        "F2D1086DFD8A58088CE33BC1EFC2C94878E4ECCCF4972228C133FD46F5C1DD6B",cancel,report);
                    Extract(archive,dir,cancel);
                }else{
                    Fetch("https://github.com/ggml-org/whisper.cpp/releases/download/b5907/whisper-bin-x64.zip",archive,9168428,
                        "ecca07b277d943e9b9f4712856a144b857271a6b333104e511e1988e80db582b",cancel,report);
                    Extract(archive,dir,cancel);
                    Fetch("https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-"+model+".bin",
                        Path.Combine(dir,"model.bin"),Sizes[index],Hashes[index],cancel,report);
                }
                cancel.ThrowIfCancellationRequested();
                if(disabled)File.WriteAllText(Path.Combine(dir,"disabled"),"");
                Commit(dir,cancel);
                progress(100);
            }finally{
                if(Directory.Exists(dir) && model=="quicklook"){
                    File.Delete(Path.Combine(dir,"engine.zip"));
                    QuickLookPackage.Remove(dir);
                }
                else if(Directory.Exists(dir) && model=="editor")EditorPackage.Remove(dir);
                else if(Directory.Exists(dir)){
                    foreach(string path in Directory.EnumerateFiles(dir))File.Delete(path);
                    Directory.Delete(dir);
                }
            }
        }
    }
}
