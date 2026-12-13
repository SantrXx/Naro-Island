using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Diagnostics;
using System.ComponentModel;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading.Tasks;
namespace Naro {
    internal sealed class FrameMeter:IDisposable {
        MemoryMappedFile memory;
        MemoryMappedViewAccessor view;
        Process process;
        bool started;
        internal bool Elevated;
        internal async void Start(bool elevate){
            if(started)return;
            started=true;
            Elevated=elevate;
            try{
                var id=Guid.NewGuid().ToString("N");
                if (elevate)
                {
                    var security = new MemoryMappedFileSecurity();
                    using (var identity = WindowsIdentity.GetCurrent())
                        security.AddAccessRule(new AccessRule<MemoryMappedFileRights>(
                            identity.User, MemoryMappedFileRights.FullControl, AccessControlType.Allow));
                    security.AddAccessRule(new AccessRule<MemoryMappedFileRights>(
                        new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
                        MemoryMappedFileRights.ReadWrite, AccessControlType.Allow));
                    memory = MemoryMappedFile.CreateNew("NaroMeter" + id, 32, MemoryMappedFileAccess.ReadWrite,
                        MemoryMappedFileOptions.None, security, HandleInheritability.None);
                }
                else memory = MemoryMappedFile.CreateNew("NaroMeter" + id, 32);
                view=memory.CreateViewAccessor();
                view.Write(0,-1);view.Write(8,1);view.Write(12,Environment.TickCount);
                var launched = await Task.Run(() => Process.Start(LaunchOptions(id, elevate)));
                if (view == null) { if (launched != null) launched.Dispose(); return; }
                if (launched == null) { view.Write(0, -3); return; }
                process=launched;
            }
            catch (Win32Exception error) { if (view != null) view.Write(0, error.NativeErrorCode == 1223 ? -2 : -3); }
            catch { if (view != null) view.Write(0, -3); }
        }
        internal static ProcessStartInfo LaunchOptions(string id, bool elevate)
        {
            return new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "NaroMeter.exe"), id)
            {
                UseShellExecute = elevate, Verb = elevate ? "runas" : "",
                CreateNoWindow = !elevate, WindowStyle = ProcessWindowStyle.Hidden
            };
        }
        internal int Read(uint pid){
            if(view==null)return -3;
            view.Write(12,Environment.TickCount);
            int fps=view.ReadInt32(0);
            if(fps<=-2)return fps;
            if(process!=null && process.HasExited)return -3;
            if(view.ReadUInt32(4)!=pid || unchecked(Environment.TickCount-view.ReadInt32(16))>2500)return -1;
            return fps;
        }
        public void Dispose(){
            if(view!=null){view.Write(8,0);view.Dispose();view=null;}
            if(memory!=null)memory.Dispose();
            if(process!=null)process.Dispose();
        }
    }
}
