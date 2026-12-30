using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Naro
{
    internal static class SensorPackage
    {
        private static string[] Names()
        {
            using(var file=new StreamReader(typeof(SensorPackage).Assembly.GetManifestResourceStream("Naro.SensorList")))
                return file.ReadToEnd().Split(new[]{'\n','\r'},StringSplitOptions.RemoveEmptyEntries);
        }
        internal static void Build(string dir,CancellationToken cancel,Action<long> report)
        {
            var archive=Path.Combine(dir,"engine.zip");
            EnginePackage.Fetch("https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/download/v0.9.6/LibreHardwareMonitor.zip",
                archive,6632626,"086D9F1B5A99E643EDC2CFAAAC16051685B551E4C5AC0B32A57C58C0E529C001",cancel,report);
            using(var zip=ZipFile.OpenRead(archive))foreach(string name in Names()){
                cancel.ThrowIfCancellationRequested();
                if(Path.GetFileName(name)!=name)throw new InvalidDataException();
                zip.GetEntry(name).ExtractToFile(Path.Combine(dir,name),false);
            }
            File.Delete(archive);
            string source=Path.Combine(dir,"NaroSensors.cs");
            using(var code=typeof(SensorPackage).Assembly.GetManifestResourceStream("Naro.SensorSource"))
            using(var stream=File.Open(source,FileMode.CreateNew,FileAccess.Write))code.CopyTo(stream);
            MediaProcess.Run(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(),"csc.exe"),cancel,
                "/nologo","/platform:x64","/target:exe","/optimize+","/codepage:65001","/out:"+Path.Combine(dir,"NaroSensors.exe"),
                "/r:"+Path.Combine(dir,"LibreHardwareMonitorLib.dll"),"/r:System.Web.Extensions.dll",source);
        }
        private static readonly object gate=new object();
        private static Process worker;
        private static string selection;
        internal static void Remove(string root)
        {
            Stop();
            foreach(string name in Names().Concat(new[]{"NaroSensors.exe","NaroSensors.cs","disabled"}))File.Delete(Path.Combine(root,name));
            if(!Directory.EnumerateFileSystemEntries(root).Any())Directory.Delete(root);
        }
        internal static void Stop()
        {
            lock(gate){
                if(worker==null)return;
                try{
                    worker.StandardInput.Close();
                    if(!worker.WaitForExit(1200))worker.Kill();
                }catch(InvalidOperationException){}catch(IOException){}
                finally{worker.Dispose();worker=null;}
            }
        }
        internal static Dictionary<string,string> Read(string path,string[] ids)
        {
            lock(gate){
                try{
                    bool scan=ids==null;
                    string arguments=scan?"":string.Join(" ",ids.Select(Platform.Quote));
                    if(worker!=null && (worker.HasExited || selection!=arguments))Stop();
                    if(worker==null){
                        selection=arguments;
                        worker=Process.Start(new ProcessStartInfo(path,arguments){
                            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(path),
                            RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8});
                    }else worker.StandardInput.WriteLine("next");
                    var line=worker.StandardOutput.ReadLineAsync();
                    if(!line.Wait(7000) || line.Result==null)throw new IOException(L.T("hud.nosensor"));
                    var values=new JavaScriptSerializer().Deserialize<Dictionary<string,string>>(line.Result);
                    if(scan)Stop();
                    else foreach(string key in values.Keys.ToArray())values[key]=values[key].Replace(" RPM"," "+L.T("hud.rpm"));
                    return values;
                }catch{Stop();throw;}
            }
        }
    }
}
