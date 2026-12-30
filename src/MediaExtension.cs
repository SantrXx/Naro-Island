using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Naro
{
    // Trusted manifest compiled into the application. No remotely supplied paths or commands.
    internal sealed class MediaExtension
    {
        internal const string Version="9.0.2";
        private const string Prefix="ffmpeg-"+Version+"-essentials_build/";
        private const string Url="https://www.gyan.dev/ffmpeg/builds/packages/ffmpeg-"+Version+"-essentials_build.zip";
        private const long Size=114768076;
        private const string Digest="60F467265B1E312373DBCD92200C2618A74850F98D3D078E94296BB3FA2047BA";
        private static readonly Dictionary<string,string> Manifest=new Dictionary<string,string>{
            {"bin/ffmpeg.exe","3256173F3F8BFFD7DF12227C68ADF68025EDB1832273A9530688A7BB1ED8EDEC"},
            {"bin/ffprobe.exe","F0D36ECBBDD3BCFAC3EFA078C96C7271C2E68B3810595552AC3B7F17E9A65C52"},
            {"LICENSE","8CEB4B9EE5ADEDDE47B31E975C1D90C73AD27B6B165A1DCD80C7C545EB65B903"}
        };
        internal static readonly MediaExtension Shared=new MediaExtension(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Naro","extensions","ffmpeg"));
        internal readonly string Root;
        internal MediaExtension(string path){Root=Path.GetFullPath(path);}
        private string State {get{return Path.Combine(Root,"active.txt");}}
        private string Disabled {get{return Path.Combine(Root,"disabled");}}
        private string Active {
            get {
                if(!File.Exists(State))return null;
                string name=File.ReadAllText(State);
                Guid id;
                return Guid.TryParseExact(name,"N",out id)?Path.Combine(Root,name):null;
            }
        }
        internal bool Installed {get{var dir=Active;return dir!=null && Manifest.Keys.All(key=>File.Exists(Path.Combine(dir,Path.GetFileName(key))));}}
        internal bool Enabled {get{return Installed && !File.Exists(Disabled);}}
        internal string Binary(string name)
        {
            try{
                if(!Enabled || (name!="ffmpeg" && name!="ffprobe"))return null;
                return Path.Combine(Active,name+".exe");
            }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
        }
        internal string InstalledVersion {get{
            var folder=Active;
            return folder==null ? null : File.ReadAllText(Path.Combine(folder,"version.txt"));
        }}
        internal void Enable(bool value)
        {
            if(value)File.Delete(Disabled);
            else File.WriteAllText(Disabled,"");
        }

        internal static void RequireSpace(long available)
        {
            if(available < Size+210680139L+4194304L)throw new IOException(L.T("ext.space"));
        }
        private void Prepare()
        {
            if(!Environment.Is64BitProcess || Environment.OSVersion.Version.Build<17763)
                throw new PlatformNotSupportedException(L.T("ext.compat"));
            RequireSpace(new DriveInfo(Path.GetPathRoot(Root)).AvailableFreeSpace);
            Directory.CreateDirectory(Root);
            RejectLink(Root);
        }
        private static void RejectLink(string path)
        {
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                throw new IOException(L.T("symbolic.links.and.online.only.files"));
        }
        private static void Check(bool success)
        {
            if(!success)throw new InvalidDataException(L.T("ext.corrupt"));
        }
        internal static void Verify(string path,string digest,CancellationToken cancel)
        {
            using(var sha=SHA256.Create())
            using(var stream=File.OpenRead(path)){
                var buffer=new byte[131072];int n;
                while((n=stream.Read(buffer,0,buffer.Length))!=0){
                    cancel.ThrowIfCancellationRequested();
                    sha.TransformBlock(buffer,0,n,buffer,0);
                }
                sha.TransformFinalBlock(buffer,0,0);
                Check(BitConverter.ToString(sha.Hash).Replace("-","")==digest);
            }
        }
        internal async Task Install(IProgress<int> progress, CancellationToken token)
        {
            Prepare();
            string archive=Path.Combine(Root,Guid.NewGuid().ToString("N")+".download");
            try{
                using(var limit=CancellationTokenSource.CreateLinkedTokenSource(token))
                using(var client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false})){
                    limit.CancelAfter(TimeSpan.FromMinutes(15));
                    using(var response=await client.GetAsync(Url,HttpCompletionOption.ResponseHeadersRead,limit.Token).ConfigureAwait(false)){
                        response.EnsureSuccessStatusCode();
                        Check((response.Content.Headers.ContentLength??Size)==Size);
                        using(var source=await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        using(var registration=limit.Token.Register(source.Dispose))
                        using(var output=File.Open(archive,FileMode.CreateNew,FileAccess.Write)){
                            var buffer=new byte[131072];int n,previous=-1;long total=0;
                            while((n=await source.ReadAsync(buffer,0,buffer.Length,limit.Token).ConfigureAwait(false))>0){
                                Check((total+=n)<=Size);
                                await output.WriteAsync(buffer,0,n,limit.Token).ConfigureAwait(false);
                                int percent=(int)(total*80/Size);
                                if(previous!=percent){progress.Report(percent);previous=percent;}
                            }
                            Check(total==Size);
                        }
                    }
                }
                await Task.Run(()=>InstallArchive(archive,progress,token),token).ConfigureAwait(false);
            }finally{if(File.Exists(archive))File.Delete(archive);}
        }

        internal void InstallArchive(string archive,IProgress<int> progress,CancellationToken token)
        {
            Prepare();
            token.ThrowIfCancellationRequested();
            Check(new FileInfo(archive).Length==Size);
            Verify(archive,Digest,token);
            var id=Guid.NewGuid().ToString("N");
            var staging=Path.Combine(Root,id+".pending");
            var folder=Path.Combine(Root,id);
            var temp=folder+".txt";
            var old=Active;
            bool published=false;
            try{
                Directory.CreateDirectory(staging);
                using(var zip=ZipFile.OpenRead(archive)){
                    int count=0;
                    foreach(var item in Manifest){
                        var e=zip.GetEntry(Prefix+item.Key);
                        Check(e!=null && e.Length<=106000000);
                        // Only the three fixed basenames above can become output paths.
                        var target=Path.Combine(staging,Path.GetFileName(item.Key));
                        using(var stream=e.Open())
                        using(var output=File.Open(target,FileMode.CreateNew,FileAccess.Write)){
                            byte[] buffer=new byte[131072];int n;
                            while((n=stream.Read(buffer,0,buffer.Length))>0){
                                token.ThrowIfCancellationRequested();
                                output.Write(buffer,0,n);
                            }
                        }
                        Verify(target,item.Value,token);
                        if(progress!=null)progress.Report(80+6*(++count));
                    }
                }
                File.WriteAllText(Path.Combine(staging,"version.txt"),Version);
                Directory.Move(staging,folder);
                File.WriteAllText(temp,id);
                token.ThrowIfCancellationRequested();
                if(File.Exists(State))File.Replace(temp,State,null);
                else File.Move(temp,State);
                published=true;
                Enable(true);
                if(old!=null)TryClean(old);
                if(progress!=null)progress.Report(100);
            }
            finally{
                if(!published){File.Delete(temp);TryClean(staging);TryClean(folder);}
            }
        }

        private static void TryClean(string folder)
        {
            try{Clean(folder);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        private static void Clean(string dir)
        {
            if(!Directory.Exists(dir))return;
            RejectLink(dir);
            foreach(string file in new[]{"ffmpeg.exe","ffprobe.exe","LICENSE","version.txt"})
                File.Delete(Path.Combine(dir,file));
            if(!Directory.EnumerateFileSystemEntries(dir).Any())Directory.Delete(dir);
        }
        internal void Remove()
        {
            RejectLink(Root);
            var folder=Active;
            if(folder!=null)Clean(folder);
            File.Delete(State);
            File.Delete(Disabled);
        }

        internal long Benchmark(CancellationToken token)
        {
            string exe=Binary("ffmpeg");
            if(exe==null)throw new IOException(L.T("ext.absent"));
            var watch=Stopwatch.StartNew();
            using(var p=Process.Start(new ProcessStartInfo(exe,
                "-nostdin -loglevel error -f lavfi -i testsrc2=size=1280x720:rate=30 -frames:v 30 -c:v libx264 -preset veryfast -f null -"){
                UseShellExecute=false,CreateNoWindow=true})){
                while(!p.WaitForExit(100)){
                    if(token.IsCancellationRequested || watch.Elapsed.TotalMinutes>2){
                        p.Kill();p.WaitForExit();token.ThrowIfCancellationRequested();throw new TimeoutException();
                    }
                }
                if(p.ExitCode!=0)throw new IOException("FFmpeg · "+p.ExitCode);
            }
            return watch.ElapsedMilliseconds;
        }
    }
}
