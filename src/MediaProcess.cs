using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;

namespace Naro
{
    internal static class MediaProcess
    {
        private static string Tail(StreamReader reader,Action<string> consume=null)
        {
            var data=new StringBuilder();var buffer=new char[4096];int n;
            while((n=reader.Read(buffer,0,buffer.Length))>0){
                if(consume!=null)consume(new string(buffer,0,n));
                data.Append(buffer,0,n);
                if(data.Length>65536)data.Remove(0,data.Length-65536);
            }
            return data.ToString();
        }

        internal static string Run(string exe,CancellationToken cancel,params string[] args)
        {
            return Watch(exe,cancel,null,args);
        }
        internal static string Watch(string exe,CancellationToken cancel,Action<string> report,params string[] args)
        {
            cancel.ThrowIfCancellationRequested();
            if(string.IsNullOrEmpty(exe) || !File.Exists(exe))throw new FileNotFoundException(L.T("ext.absent"),exe);
            var info=new ProcessStartInfo(exe,string.Join(" ",args.Select(Platform.Quote))){
                CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,
                RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8
            };
            using(var child=Process.Start(info)){
                child.StandardInput.Close();
                string pending="";
                Action<string> observe=null;
                if(report!=null)observe=chunk=>{
                    var lines=(pending+chunk).Split('\n');
                    pending=lines.Last();
                    if(pending.Length>256)pending="";
                    for(int i=0;i<lines.Length-1;i++){
                        if(!lines[i].StartsWith("out_time=",StringComparison.Ordinal))continue;
                        var stamp=lines[i].Substring(9).Trim();
                        if(stamp.Length>=8 && stamp[2]==':')report(stamp.Substring(0,8));
                    }
                };
                var stdout=Task.Run(()=>Tail(child.StandardOutput,observe));
                var stderr=Task.Run(()=>Tail(child.StandardError));
                while(!child.WaitForExit(100)){
                    if(!cancel.IsCancellationRequested)continue;
                    try{child.Kill();}catch(InvalidOperationException){}
                    child.WaitForExit();
                }
                Task.WaitAll(stdout,stderr);
                cancel.ThrowIfCancellationRequested();
                if(child.ExitCode!=0)throw new IOException(Path.GetFileName(exe)+" · "+child.ExitCode+" · "+stderr.Result.Trim());
                return stdout.Result;
            }
        }
        internal static string Output(string path,string extension)
        {
            var folder=Path.GetDirectoryName(path);
            return FileOperations.Unique(Path.Combine(folder,Path.GetFileNameWithoutExtension(path)+extension),p=>File.Exists(p)||Directory.Exists(p));
        }
    }
}
