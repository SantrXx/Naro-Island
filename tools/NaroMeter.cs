using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;

[assembly:System.Reflection.AssemblyTitle("Naro · FPS")]
[assembly:System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly:System.Reflection.AssemblyFileVersion("1.0.0.0")]
[assembly:System.Reflection.AssemblyInformationalVersion("1.0")]
internal static class NaroMeter {
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint id);
    static uint Active(){uint pid;GetWindowThreadProcessId(GetForegroundWindow(),out pid);return pid;}
    const string Digest="809C339627136CB618B1C702A330045614D90BED42A9A4C74F0D817D8142845A";
    static string file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"PresentMon.exe");
    static ProcessStartInfo Options(string flags){
        return new ProcessStartInfo(file,flags){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Environment.SystemDirectory};
    }
    sealed class Sample{internal double Ms; internal int N;}
    static readonly Dictionary<string,Sample> samples=new Dictionary<string,Sample>();
    static uint current;
    static int interval=-1;
    static readonly object gate=new object();
    static void Frame(string line){
        if(string.IsNullOrEmpty(line))return;
        if(line.StartsWith("\"")){int end=line.IndexOf("\",",StringComparison.Ordinal);if(end>0)line=line.Substring(end+1);}
        var fields=line.Split(',');
        if(fields.Length<4)return;
        if(fields[1].Trim().Equals("ProcessID",StringComparison.OrdinalIgnoreCase)){
            interval=Array.FindIndex(fields,t=>t.Trim().Equals("MsBetweenPresents",StringComparison.OrdinalIgnoreCase));return;
        }
        uint id;
        if(!uint.TryParse(fields[1],out id) || current!=id)return;
        lock(gate){
            if(current!=id)return;
            Sample s;
            if(!samples.TryGetValue(fields[2],out s))samples.Add(fields[2],s=new Sample());
            double dt;
            if(interval>=0 && interval<fields.Length && double.TryParse(fields[interval],NumberStyles.Float,CultureInfo.InvariantCulture,out dt) && dt>0 && dt<=2000)s.Ms+=dt;
            else if(interval>=0)return;
            s.N++;
        }
    }
    static int Take(uint pid,double elapsed){
        lock(gate){
            Sample main=null;
            foreach(var s in samples.Values)if(main==null || s.N>main.N)main=s;
            int value=current!=pid || main==null ? -1 : (int)Math.Round(1000*main.N/(main.Ms>0?main.Ms:elapsed));
            samples.Clear();current=pid;
            return value;
        }
    }
    static int Main(string[] args){
        try{
            if(args.Length==1 && args[0]=="--test"){
                current=123;
                Frame("Application,ProcessID,SwapChainAddress,MsBetweenPresents");
                for(int i=0;i<110;i++)Frame("sample,123,chain1,5.0");
                Frame("sample,123,chain2,7.8");Frame("other,234,chain1,8.0");
                return Take(123,1000)==200 && Take(999,1000)==-1?0:1;
            }
            Guid guid;
            if(args.Length!=1 || !Guid.TryParseExact(args[0],"N",out guid))return 1;
            var channel="NaroMeter"+guid.ToString("N");
            using(var shared=MemoryMappedFile.OpenExisting(channel, MemoryMappedFileRights.ReadWrite))
            using(var view=shared.CreateViewAccessor(0,32))
            using(var stream=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var sha=SHA256.Create()){
                if(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","")!=Digest){view.Write(0,-3);return 3;}
                var session=" --session_name "+channel;
                var options=Options("--output_stdout --v1_metrics --no_console_stats --no_track_display --no_track_gpu --no_track_input"+session);
                options.RedirectStandardError=options.RedirectStandardOutput=true;
                using(var pm=new Process{StartInfo=options}){
                    bool denied=false;
                    pm.OutputDataReceived+=(s,e)=>Frame(e.Data);
                    pm.ErrorDataReceived+=(s,e)=>{if(e.Data!=null && (e.Data.Contains("access denied")||e.Data.Contains("Performance Log Users")))denied=true;};
                    current=Active();
                    pm.Start();
                    try{
                        pm.BeginOutputReadLine();pm.BeginErrorReadLine();
                        var timer=Stopwatch.StartNew();var uptime=Stopwatch.StartNew();
                        while(!pm.WaitForExit(200)){
                            if(view.ReadInt32(8)==0 || uptime.ElapsedMilliseconds>15000 && unchecked(Environment.TickCount-view.ReadInt32(12))>15000)break;
                            if(timer.ElapsedMilliseconds<900)continue;
                            uint id=Active();int fps=Take(id,timer.Elapsed.TotalMilliseconds);timer.Restart();
                            view.Write(4,id);view.Write(0,fps);view.Write(16,Environment.TickCount);
                        }
                        if(pm.HasExited){pm.WaitForExit();view.Write(0,denied?-2:-3);}
                    }finally{
                        if(!pm.HasExited){
                            using(var stop=Process.Start(Options("--terminate_existing_session"+session)))stop.WaitForExit(2000);
                            if(!pm.WaitForExit(1500))pm.Kill();
                        }
                    }
                }
            }
            return 0;
        }catch{return 4;}
    }
}
