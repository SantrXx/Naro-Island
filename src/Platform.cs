using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Windows.Input;
using Microsoft.Win32;
using Windows.Devices.Radios;

namespace Naro
{
    internal static class WinRt
    {
        private static readonly MethodInfo AsTask = typeof(System.WindowsRuntimeSystemExtensions).GetMethods()
            .Single(method => method.Name == "AsTask" && method.IsGenericMethodDefinition &&
                method.GetGenericArguments().Length == 1 && method.GetParameters().Length == 1 &&
                method.GetParameters()[0].ParameterType.Name.StartsWith("IAsyncOperation", StringComparison.Ordinal));

        public static Task WaitAction(object action)
        {
            var convert=typeof(System.WindowsRuntimeSystemExtensions).GetMethods().Single(method =>
                method.Name=="AsTask" && !method.IsGenericMethod && method.GetParameters().Length==1 &&
                method.GetParameters()[0].ParameterType.Name=="IAsyncAction");
            return (Task)convert.Invoke(null,new[]{action});
        }

        public static Task<T> Wait<T>(object operation)
        {
            return (Task<T>)AsTask.MakeGenericMethod(typeof(T)).Invoke(null, new[] { operation });
        }
    }

    internal static partial class Platform
    {
        public const int ClipboardUpdate = 0x031D;
        public const int Hotkey = 0x0312;
        public const int DeviceChange = 0x0219;
        public const int PowerBroadcast = 0x0218;
        public const int DisplayChange = 0x007E;
        public const int NoActivate = 0x0010;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr handle, IntPtr after, int x, int y, int width, int height, int flags);
        [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr handle);
        [DllImport("user32.dll")] public static extern bool AddClipboardFormatListener(IntPtr handle);
        [DllImport("user32.dll")] public static extern bool RemoveClipboardFormatListener(IntPtr handle);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr handle, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr handle, int id);
        [DllImport("user32.dll")] public static extern bool LockWorkStation();
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint process);
        [DllImport("user32.dll")] private static extern IntPtr GetKeyboardLayout(uint thread);
        [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr RegisterDeviceNotification(IntPtr handle, IntPtr filter, uint flags);
        [DllImport("user32.dll")] public static extern bool UnregisterDeviceNotification(IntPtr handle);

        [StructLayout(LayoutKind.Sequential)]
        private struct Bounds { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Bounds bounds);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder name, int size);

        public static bool Fullscreen(IntPtr panel, string monitor)
        {
            IntPtr other = GetForegroundWindow();
            Bounds rect;
            if (other == IntPtr.Zero || other == panel || !GetWindowRect(other, out rect)) return false;
            var screen = GetScreen(monitor).Bounds;
            if (rect.Left > screen.Left || rect.Top > screen.Top || rect.Right < screen.Right || rect.Bottom < screen.Bottom) return false;
            var name = new StringBuilder(128);
            GetClassName(other, name, name.Capacity);
            return name.ToString() != "Progman" && name.ToString() != "WorkerW" && name.ToString() != "Shell_TrayWnd";
        }

        public static Screen GetScreen(string name)
        {
            return Screen.AllScreens.FirstOrDefault(screen => screen.DeviceName == name) ?? Screen.PrimaryScreen;
        }

        public static string KeyboardLayout(out long identifier)
        {
            identifier = 0;
            IntPtr foreground = GetForegroundWindow();
            if (foreground == IntPtr.Zero) return null;
            uint process;
            uint thread = GetWindowThreadProcessId(foreground, out process);
            identifier = GetKeyboardLayout(thread).ToInt64();
            if (identifier == 0) return null;
            int code = (int)(identifier & 0xFFFF);
            try { return CultureInfo.GetCultureInfo(code).TwoLetterISOLanguageName.ToUpperInvariant(); }
            catch (CultureNotFoundException) { return code.ToString("X4"); }
        }

        public static IntPtr WatchDevices(IntPtr handle)
        {
            IntPtr filter = Marshal.AllocHGlobal(32);
            try
            {
                Marshal.Copy(new byte[32], 0, filter, 32);
                Marshal.WriteInt32(filter, 0, 32);
                Marshal.WriteInt32(filter, 4, 5);
                return RegisterDeviceNotification(handle, filter, 4);
            }
            finally { Marshal.FreeHGlobal(filter); }
        }

        public static bool ParseHotkey(string text, out uint modifiers, out uint code)
        {
            modifiers = 0x4000;
            code = 0;
            if (string.IsNullOrWhiteSpace(text)) return true;
            string[] parts = text.Split('+').Select(part => part.Trim()).ToArray();
            foreach (string part in parts.Take(parts.Length - 1))
            {
                switch (part.ToUpperInvariant())
                {
                    case "ALT": modifiers |= 1; break;
                    case "CTRL": modifiers |= 2; break;
                    case "SHIFT": modifiers |= 4; break;
                    case "WIN": modifiers |= 8; break;
                    default: return false;
                }
            }
            Key key;
            string last = parts.Last();
            if (last.Length == 1 && last[0] >= '0' && last[0] <= '9') last = "D" + last;
            if (!Enum.TryParse<Key>(last, true, out key) || key == Key.System || key == Key.None ||
                key == Key.LeftAlt || key == Key.RightAlt || key == Key.LeftCtrl || key == Key.RightCtrl ||
                key == Key.LeftShift || key == Key.RightShift || key == Key.LWin || key == Key.RWin)
                return false;
            code = (uint)KeyInterop.VirtualKeyFromKey(key);
            return code > 0 && ((modifiers & 0xF) != 0 || (key >= Key.F1 && key <= Key.F24));
        }

        internal static bool ShellDialog(IntPtr self){
            var window=GetForegroundWindow();
            if(window==self || window==IntPtr.Zero)return false;
            var name=new StringBuilder(128);
            GetClassName(window,name,name.Capacity);
            switch(name.ToString()){
                case "#32770":case "OperationStatusWindow":case "TaskDialog":case "FileOperationWindow":return true;
                default:return false;
            }
        }

        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static string StartupCommand(string exe) { return Quote(exe) + " --quiet"; }

        public static string ReadStartup(string path = RunKey)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(path))
                return key == null ? null : key.GetValue("NaroDesktop") as string;
        }

        public static void WriteStartup(string command, string path = RunKey)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(path))
            {
                if (command != null) key.SetValue("NaroDesktop", command);
                else key.DeleteValue("NaroDesktop", false);
            }
            if (ReadStartup(path) != command) throw new IOException(L.T("windows.could.not.save.the.startup"));
        }

        public static string Quote(string value)
        {
            if (value.Length > 0 && !value.Any(ch => char.IsWhiteSpace(ch) || ch == '"')) return value;
            var result = new StringBuilder("\"");
            int slashes = 0;
            foreach (char ch in value)
            {
                if (ch == '\\') { slashes++; continue; }
                result.Append('\\', ch == '"' ? slashes * 2 + 1 : slashes);
                result.Append(ch);
                slashes = 0;
            }
            return result.Append('\\', slashes * 2).Append('"').ToString();
        }

        public static ProcessStartInfo SystemCommand(string file, string args)
        {
            return new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, file), args)
            {
                UseShellExecute = false, CreateNoWindow = true
            };
        }

        public static void Power(string action)
        {
            if (action == "lock")
            {
                if (!LockWorkStation()) throw new Win32Exception();
                return;
            }
            if (action == "sleep")
            {
                if (!System.Windows.Forms.Application.SetSuspendState(PowerState.Suspend, false, false))
                    throw new InvalidOperationException(L.T("windows.could.not.enter.sleep.mode"));
                return;
            }
            using (Process process=Process.Start(PowerCommand(action))) { }
        }
        internal static ProcessStartInfo PowerCommand(string action){
            if(action!="shutdown" && action!="restart")throw new ArgumentException(L.T("unknown.power.command"));
            return SystemCommand("shutdown.exe",action=="restart"?"/r /t 0":"/s /t 0");
        }

        public sealed class VpnProfile
        {
            public string Name { get; set; }
            public string Status { get; set; }
            public bool Global { get; set; }
            public bool Connected { get { return string.Equals(Status, "Connected", StringComparison.OrdinalIgnoreCase); } }
        }

        public static async Task<VpnProfile[]> VpnProfiles()
        {
            string script = "[Console]::OutputEncoding=[Text.Encoding]::UTF8; $ErrorActionPreference='Stop';" +
                "$local=Get-VpnConnection; $global=Get-VpnConnection -AllUserConnection;" +
                "ConvertTo-Json -Compress -InputObject @(@($local)+@($global) | Where-Object { $_ } |" +
                " ForEach-Object { @{Name=$_.Name;Status=$_.ConnectionStatus.ToString();Global=$_.AllUserConnection} })";
            string args = "-NoLogo -NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            string result = await Run("WindowsPowerShell\\v1.0\\powershell.exe", args);
            return new JavaScriptSerializer().Deserialize<VpnProfile[]>(result.Trim()) ?? new VpnProfile[0];
        }

        [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr window,int command);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr window);
        private static IntPtr HappWindow()
        {
            foreach(var p in Process.GetProcessesByName("Happ"))
                using(p) { try{ if(p.MainWindowHandle!=IntPtr.Zero && IsWindowVisible(p.MainWindowHandle)) return p.MainWindowHandle; } catch(InvalidOperationException){} }
            return IntPtr.Zero;
        }
        public static async Task BackgroundHapp()
        {
            bool hidden=HappWindow()==IntPtr.Zero;
            using(Process.Start(new ProcessStartInfo("happ://toggle"){UseShellExecute=true,WindowStyle=ProcessWindowStyle.Hidden})){}
            if(!hidden)return;
            for(int i=0;i<32;i++){
                await Task.Delay(60);
                var hwnd=HappWindow();
                if(hwnd!=IntPtr.Zero){ShowWindowAsync(hwnd,0);break;}
            }
        }

        public static bool HappInstalled()
        {
            using(var key=Registry.ClassesRoot.OpenSubKey(@"happ\shell\open\command"))
                return key!=null && Convert.ToString(key.GetValue("")).IndexOf("Happ.exe",StringComparison.OrdinalIgnoreCase)>=0;
        }

        public static bool HappTunnel()
        {
            return System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().Any(adapter =>
                adapter.Name.StartsWith("happ",StringComparison.OrdinalIgnoreCase) &&
                adapter.OperationalStatus==System.Net.NetworkInformation.OperationalStatus.Up);
        }

        public static Task<string> ToggleVpn(VpnProfile profile)
        {
            string baseFolder = Environment.GetFolderPath(profile.Global
                ? Environment.SpecialFolder.CommonApplicationData
                : Environment.SpecialFolder.ApplicationData);
            string pbk = Path.Combine(baseFolder, @"Microsoft\Network\Connections\Pbk\rasphone.pbk");
            if (profile.Name.StartsWith("/", StringComparison.Ordinal))
                throw new InvalidOperationException(L.T("rename.the.vpn.profile.so.its"));
            string args = Quote(profile.Name) + (profile.Connected ? " /disconnect" : "") +
                (File.Exists(pbk) ? " /phonebook:" + Quote(pbk) : "");
            return Run("rasdial.exe", args);
        }

        private static async Task<string> Run(string command, string args)
        {
            var info = SystemCommand(command, args);
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            info.StandardOutputEncoding = command.EndsWith("powershell.exe", StringComparison.OrdinalIgnoreCase)
                ? Encoding.UTF8 : Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
            info.StandardErrorEncoding = info.StandardOutputEncoding;
            using (Process process = Process.Start(info))
            {
                Task<string[]> read = Task.WhenAll(process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
                if (await Task.WhenAny(read, Task.Delay(15000)) != read)
                {
                    try { process.Kill(); } catch (InvalidOperationException) { }
                    throw new TimeoutException(L.T("windows.did.not.respond.within.15"));
                }
                string[] result = await read;
                if (!await Task.Run(() => process.WaitForExit(2000)))
                    throw new TimeoutException(L.T("windows.did.not.complete.the.command"));
                if (process.ExitCode != 0)
                    throw new InvalidOperationException((result[1] + " " + result[0]).Trim() + L.T("code") + process.ExitCode + ")");
                return result[0];
            }
        }

        public static async Task<BluetoothState> Bluetooth(bool toggle)
        {
            if (toggle && await WinRt.Wait<RadioAccessStatus>(Radio.RequestAccessAsync()) != RadioAccessStatus.Allowed)
                throw new InvalidOperationException(L.T("windows.denied.access.to.bluetooth.controls"));
            var radios = (await WinRt.Wait<IReadOnlyList<Radio>>(Radio.GetRadiosAsync())).Where(radio => radio.Kind == RadioKind.Bluetooth).ToArray();
            if (radios.Length == 0) return BluetoothState.Unavailable;
            bool on = radios.Any(radio => radio.State == RadioState.On);
            if (!toggle) return on ? BluetoothState.On : BluetoothState.Off;
            foreach (Radio radio in radios)
            {
                if (await WinRt.Wait<RadioAccessStatus>(radio.SetStateAsync(on ? RadioState.Off : RadioState.On)) != RadioAccessStatus.Allowed)
                    throw new InvalidOperationException(L.T("windows.could.not.change.bluetooth.state"));
            }
            return on ? BluetoothState.Off : BluetoothState.On;
        }
    }

    internal sealed class Hardware : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Memory
        {
            public uint Length, Load;
            public ulong Total, Available, Page, AvailablePage, Virtual, AvailableVirtual, Extended;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CounterItem
        {
            public IntPtr Name;
            public uint Status;
            public double Value;
        }

        [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref Memory memory);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhOpenQuery(string source, IntPtr user, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
        [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint bytes, out uint count, IntPtr buffer);

        [StructLayout(LayoutKind.Explicit)]
        private struct Reading {
            [FieldOffset(0)]public uint Status;
            [FieldOffset(8)]public double Value;
        }
        [DllImport("pdh.dll")] private static extern uint PdhGetFormattedCounterValue(IntPtr counter,uint flags,IntPtr type,out Reading result);
        private IntPtr query,cpuQuery,gpu,utility;
        private long previousIdle, previousTotal;

        public double[] Read(int mask=28)
        {
            if((mask&8)!=0 && query==IntPtr.Zero && PdhOpenQuery(null,IntPtr.Zero,out query)==0)
                PdhAddEnglishCounter(query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out gpu);
            if((mask&4)!=0 && cpuQuery==IntPtr.Zero && PdhOpenQuery(null,IntPtr.Zero,out cpuQuery)==0)
                PdhAddEnglishCounter(cpuQuery, @"\Processor Information(_Total)\% Processor Utility",IntPtr.Zero,out utility);
            double cpu = -1, ram = -1;
            long idle, kernel, user;
            if ((mask&4)!=0 && GetSystemTimes(out idle, out kernel, out user))
            {
                long total = kernel + user;
                if (previousTotal > 0 && total > previousTotal)
                    cpu = Clamp(100 - (idle - previousIdle) * 100.0 / (total - previousTotal));
                previousIdle = idle;
                previousTotal = total;
            }
            var memory = new Memory { Length = (uint)Marshal.SizeOf(typeof(Memory)) };
            if ((mask&16)!=0 && GlobalMemoryStatusEx(ref memory) && memory.Total>0)
                ram=Clamp(100.0*(memory.Total-memory.Available)/memory.Total);
            bool ready=(mask&8)!=0 && query!=IntPtr.Zero && PdhCollectQueryData(query)==0;
            Reading result;
            if((mask&4)!=0 && cpuQuery!=IntPtr.Zero && PdhCollectQueryData(cpuQuery)==0 && utility!=IntPtr.Zero && PdhGetFormattedCounterValue(utility,0x200,IntPtr.Zero,out result)==0 && result.Status<=1)
                cpu=Clamp(result.Value);
            return new[] { cpu, ready ? ReadGpu() : -1, ram };
        }

        private double ReadGpu()
        {
            if (gpu == IntPtr.Zero) return -1;
            uint size = 0, count;
            PdhGetFormattedCounterArray(gpu, 0x200, ref size, out count, IntPtr.Zero);
            if (size == 0 || size > 16 * 1024 * 1024) return -1;
            IntPtr bytes = Marshal.AllocHGlobal((int)size);
            try
            {
                if (PdhGetFormattedCounterArray(gpu, 0x200, ref size, out count, bytes) != 0) return -1;
                var engines = new Dictionary<string, double>();
                int stride = Marshal.SizeOf(typeof(CounterItem));
                for (int i = 0; i < count; i++)
                {
                    var item = (CounterItem)Marshal.PtrToStructure(IntPtr.Add(bytes, i * stride), typeof(CounterItem));
                    if (item.Status > 1 || item.Name == IntPtr.Zero || item.Value<=0) continue;
                    string name = Marshal.PtrToStringUni(item.Name);
                    int engine = name.IndexOf("_luid_", StringComparison.Ordinal);
                    if (engine >= 0) name = name.Substring(engine);
                    double total;
                    engines.TryGetValue(name, out total);
                    engines[name] = total + item.Value;
                }
                return engines.Count == 0 ? 0 : Clamp(engines.Values.Max());
            }
            finally { Marshal.FreeHGlobal(bytes); }
        }

        private static double Clamp(double value) { return Math.Min(100, Math.Max(0, value)); }

        public void Dispose()
        {
            if (query != IntPtr.Zero) PdhCloseQuery(query);
            if (cpuQuery != IntPtr.Zero) PdhCloseQuery(cpuQuery);
        }
    }
}
