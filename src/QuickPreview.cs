using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.IO.Pipes;
using System.Security.Principal;

namespace Naro
{
    internal static class QuickPreview
    {
        internal static string Message(string path)
        {
            if(!Path.IsPathRooted(path) || path.IndexOfAny(new[]{'|','\r','\n','\0'})>=0)throw new InvalidDataException();
            return "QuickLook.App.PipeMessages.Toggle|"+Path.GetFullPath(path)+"|";
        }
        internal enum Result { Sent, Absent, Denied, Busy, Disabled }
        private static bool Send(string path,int timeout)
        {
            using(var user=WindowsIdentity.GetCurrent())
            using(var client=new NamedPipeClientStream(".","QuickLook.App.Pipe."+user.User.Value,
                PipeDirection.Out,PipeOptions.None,TokenImpersonationLevel.Identification)){
                try{client.Connect(timeout);}catch(TimeoutException){return false;}
                using(var writer=new StreamWriter(client))writer.WriteLine(Message(path));
                return true;
            }
        }
        internal static string InstalledPath(EnginePackage package)
        {
            if(package.Ready)return package.At("QuickLook.exe");
            foreach(string parent in new[]{
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs"),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)}){
                if(string.IsNullOrEmpty(parent))continue;
                string exe=Path.Combine(parent,"QuickLook","QuickLook.exe");
                if(File.Exists(exe))return exe;
            }
            return null;
        }
        internal static bool Running(string exe=null)
        {
            bool running=false;
            using(var current=Process.GetCurrentProcess()){
                foreach(var p in Process.GetProcessesByName("QuickLook"))
                    using(p)try{
                        if(p.SessionId!=current.SessionId)continue;
                        if(exe==null || string.Equals(p.MainModule.FileName,exe,StringComparison.OrdinalIgnoreCase))running=true;
                    }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){running=true;}
            }
            return running;
        }
        // Run on a worker. Submit exactly once, including on cold start.
        internal static Result Toggle(string path)
        {
            if(path==null || (!File.Exists(path) && !Directory.Exists(path)))return Result.Absent;
            var package=new EnginePackage("quicklook");
            if(package.Installed && !package.Ready)return Result.Disabled;
            try{
                if(Send(path,55))return Result.Sent;
                bool running=Running();
                if(!running){
                    string exe=InstalledPath(package);
                    if(exe==null)return Result.Absent;
                    // QuickLook processes the first command-line argument after it
                    // starts its own listener. Never send a second Toggle here.
                    using(var app=Process.Start(new ProcessStartInfo(exe,Platform.Quote(Path.GetFullPath(path))){
                        UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(exe)})){
                        if(app==null || app.WaitForExit(900))return Result.Busy;
                        return Result.Sent;
                    }
                }
                var wait=Stopwatch.StartNew();
                while(wait.ElapsedMilliseconds<2500){
                    if(Send(path,200))return Result.Sent;
                    Thread.Sleep(35);
                }
            }catch(UnauthorizedAccessException){return Result.Denied;}
            catch(System.ComponentModel.Win32Exception e){if(e.NativeErrorCode==740 || e.NativeErrorCode==5)return Result.Denied;}
            catch(IOException){}
            return Result.Busy;
        }
    }
}
