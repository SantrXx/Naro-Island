using System;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using Microsoft.Win32;

namespace Naro
{
    internal static class DisplaySettings
    {
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        private struct Monitor
        {
            public IntPtr Handle;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Name;
        }
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window,uint flags);
        [DllImport("dxva2.dll")] private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr h,out uint count);
        [DllImport("dxva2.dll")] private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr h,uint count,[Out] Monitor[] monitors);
        [DllImport("dxva2.dll")] private static extern bool DestroyPhysicalMonitors(uint count,Monitor[] monitors);
        [DllImport("dxva2.dll")] private static extern bool GetMonitorBrightness(IntPtr h,out uint min,out uint current,out uint max);
        [DllImport("dxva2.dll")] private static extern bool SetMonitorBrightness(IntPtr h,uint value);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern IntPtr SendMessageTimeout(IntPtr h,uint msg,IntPtr wp,string data,uint flags,uint timeout,out IntPtr result);

        private const string Personalize=@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        public static bool Light(string path=Personalize){
            using(var key=Registry.CurrentUser.OpenSubKey(path))
                return key==null || Convert.ToInt32(key.GetValue("SystemUsesLightTheme",1))!=0;
        }
        internal static void WriteTheme(string path){
            int next=Light(path)?0:1;
            using(var key=Registry.CurrentUser.CreateSubKey(path)){
                key.SetValue("SystemUsesLightTheme",next,RegistryValueKind.DWord);
                key.SetValue("AppsUseLightTheme",next,RegistryValueKind.DWord);
            }
        }
        public static void ToggleTheme(){
            WriteTheme(Personalize);
            IntPtr unused;
            SendMessageTimeout(new IntPtr(65535),0x1A,IntPtr.Zero,"ImmersiveColorSet",2,300,out unused);
        }

        public static int Brightness(IntPtr window,int? value=null){
            if(value.HasValue && (value.Value<0 || value.Value>100))throw new ArgumentOutOfRangeException("value");
            var monitor=MonitorFromWindow(window,2);
            uint count;
            if(GetNumberOfPhysicalMonitorsFromHMONITOR(monitor,out count) && count>0){
                var physical=new Monitor[count];
                if(GetPhysicalMonitorsFromHMONITOR(monitor,count,physical)){
                    try{
                        uint low,now,high;
                        var h=physical[0].Handle;
                        if(GetMonitorBrightness(h,out low,out now,out high) && high>low){
                            if(value.HasValue && !SetMonitorBrightness(h,low+(uint)Math.Round((high-low)*value.Value/100.0)))
                                throw new IOException(L.T("the.monitor.rejected.the.brightness.change"));
                            return value ?? (int)Math.Round((now-low)*100.0/(high-low));
                        }
                    }finally{DestroyPhysicalMonitors(count,physical);}
                }
            }
            try{
                using(var query=new ManagementObjectSearcher(@"root\WMI","SELECT * FROM WmiMonitorBrightness WHERE Active=True"))
                using(var results=query.Get()){
                    foreach(ManagementObject panel in results){
                        if(!value.HasValue)return Convert.ToInt32(panel["CurrentBrightness"]);
                        using(var setters=new ManagementObjectSearcher(@"root\WMI","SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=True"))
                        using(var methods=setters.Get())
                        foreach(ManagementObject method in methods){
                            if(!Equals(panel["InstanceName"],method["InstanceName"]))continue;
                            if(Convert.ToInt32(method.InvokeMethod("WmiSetBrightness",new object[]{0u,(byte)value.Value}))==0)return value.Value;
                        }
                    }
                }
            }catch(ManagementException){}
            return -1;
        }
    }

    internal sealed partial class NaroWindow
    {
        private Slider brightness;
        private Button internet, themeButton;
        private readonly SemaphoreSlim displayLock=new SemaphoreSlim(1);
        private int brightnessVersion;
        private EventWaitHandle resume;
        private bool networkPaused, resuming;

        private async void LoadBrightness(Slider slider,TextBlock label){
            int level=-1;
            await displayLock.WaitAsync();
            try{ level=await Task.Run(()=>DisplaySettings.Brightness(handle)); }
            catch(Exception){}finally{displayLock.Release();}
            if(brightness!=slider || quitting)return;
            if(level<0){label.Text=L.T("ddc.ci.unavailable");return;}
            slider.Value=level; slider.IsEnabled=true;label.Text=level+"%";
            slider.ValueChanged+=async (s,e)=>{
                var version=++brightnessVersion;
                int next=(int)Math.Round(e.NewValue);
                label.Text=next+"%";
                await Task.Delay(170);
                if(version!=brightnessVersion || quitting || brightness!=slider)return;
                await displayLock.WaitAsync();
                try{
                    if(version!=brightnessVersion || quitting || brightness!=slider)return;
                    if(await Task.Run(()=>DisplaySettings.Brightness(handle,next))<0)throw new IOException(L.T("brightness.unavailable"));
                }catch(Exception ex){SetStatus(ex.Message);label.Text=L.T("error.2");}
                finally{displayLock.Release();}
            };
        }
        private UIElement DesktopControls(){
            var label=Ui.Text("…",12,"AccentInk");
            label.VerticalAlignment=VerticalAlignment.Center;
            brightness=new Slider{Minimum=0,Maximum=100,IsEnabled=false,Margin=new Thickness(10,0,10,0),IsMoveToPointEnabled=true};
            System.Windows.Automation.AutomationProperties.SetName(brightness,L.T("brightness"));
            var row=new DockPanel{Margin=new Thickness(2,0,0,10)};
            DockPanel.SetDock(label,Dock.Right);row.Children.Add(label);
            row.Children.Add(Ui.Text(L.T("brightness"),13,"Ink",true));row.Children.Add(brightness);
            LoadBrightness(brightness,label);
            internet=Ui.Button(L.T("internet"),ToggleInternet,true);
            RefreshPause();
            themeButton=Ui.Button(ThemeCaption(),async()=>{
                var button=themeButton;
                button.IsEnabled=false;
                try{await Task.Run(()=>DisplaySettings.ToggleTheme());button.Content=ThemeCaption();}
                catch(Exception ex){SetStatus(ex.Message);}
                finally{button.IsEnabled=true;}
            });
            return Ui.Card(Ui.Stack(row,Ui.Tiles(2,internet,themeButton)),11);
        }

        private static string ThemeCaption(){return DisplaySettings.Light()?L.T("use.dark.theme"):L.T("use.light.theme");}
        private void RefreshPause(){
            if(internet==null)return;
            internet.Content=resume==null?L.T("pause.internet.access"):resuming?L.T("resuming"):networkPaused?L.T("resume.internet.access"):L.T("pausing");
            internet.IsEnabled=resume==null || (networkPaused && !resuming);
        }

        // A separate elevated process owns only the temporary rule for this session.
        // Names consist solely of a generated GUID. No user text enters the script.
        internal static string PauseScript(Guid id,int parent){
            string key="NaroPause"+id.ToString("N");
            return @"$ErrorActionPreference='Stop'
$owner=Get-Process -Id "+parent+@"
$stop=[Threading.EventWaitHandle]::OpenExisting('Local\"+key+@"')
$ready=[Threading.EventWaitHandle]::OpenExisting('Local\"+key+@"Ready')
$name='"+key+@"'
if($owner.HasExited -or $stop.WaitOne(0)){exit 0}
if(Get-NetFirewallProfile -PolicyStore ActiveStore | Where-Object { $_.Enabled -eq 'False' }){exit 3}
try{
 New-NetFirewallRule -Name $name -DisplayName 'Naro Internet Pause' -Direction Outbound -RemoteAddress Internet -Action Block -Profile Any -PolicyStore ActiveStore | Out-Null
 $null=Get-NetFirewallRule -Name $name -PolicyStore ActiveStore
 $null=$ready.Set()
 while(!$owner.HasExited -and !$stop.WaitOne(350)){}
}finally{
 for($i=0;$i -lt 3;$i++){
  try{Remove-NetFirewallRule -Name $name -PolicyStore ActiveStore;break}catch{if($i -eq 2){throw};Start-Sleep -Milliseconds 400}
 }
}";
        }
        private async void ToggleInternet(){
            if(resume!=null){resuming=true;resume.Set();RefreshPause();return;}
            if(!Confirm(L.T("pause.internet.access.for.all.apps")))return;
            var id=Guid.NewGuid();
            var name=@"Local\NaroPause"+id.ToString("N");
            using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,name+"Ready"))
            using(var stop=new EventWaitHandle(false,EventResetMode.ManualReset,name)){
                resume=stop;RefreshPause();
                try{
                    var script=PauseScript(id,Process.GetCurrentProcess().Id);
                    var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),
                        "-NoProfile -NonInteractive -EncodedCommand "+Convert.ToBase64String(Encoding.Unicode.GetBytes(script))){
                        UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden};
                    using(var helper=Process.Start(info)){
                        var timeout=Stopwatch.StartNew();
                        while(!helper.HasExited && !ready.WaitOne(0)){
                            if(timeout.Elapsed.TotalSeconds>20){stop.Set();break;}
                            await Task.Delay(100);
                        }
                        networkPaused=ready.WaitOne(0);
                        RefreshPause();
                        await Task.Run(()=>helper.WaitForExit());
                        if(helper.ExitCode!=0 || !networkPaused) SetStatus(networkPaused ?
                            L.T("could.not.resume.internet.access.check") : L.T("could.not.pause.internet.access.check"));
                    }
                }catch(Exception e){stop.Set();SetStatus(e.Message);}
                finally{networkPaused=resuming=false;resume=null;RefreshPause();}
            }
        }
    }
}
