using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Naro {
    internal static partial class Platform {
        [DllImport("dwmapi.dll")] static extern int DwmGetCompositionTimingInfo(IntPtr hwnd,[In,Out]byte[] timing);
        internal static long DesktopFrames(){
            // DWM_TIMING_INFO is packed to one byte. cFrame is a 64-bit counter.
            var timing=new byte[292];
            BitConverter.GetBytes(timing.Length).CopyTo(timing,0);
            return DwmGetCompositionTimingInfo(IntPtr.Zero,timing)==0?BitConverter.ToInt64(timing,56):-1;
        }
        internal static uint ActivePid(){
            uint pid;GetWindowThreadProcessId(GetForegroundWindow(),out pid);return pid;
        }
        internal static IntPtr ActiveWindow(){return GetForegroundWindow();}
        internal static void ReturnFocus(IntPtr self,IntPtr target){
            if(target!=IntPtr.Zero && target!=self && GetForegroundWindow()==self)SetForegroundWindow(target);
        }
    }

    internal sealed class HudWindow:Window {
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h,int index,int value);
        readonly TextBlock[] values=new TextBlock[5];
        readonly Settings config;
        readonly Stopwatch clock=Stopwatch.StartNew();
        long stamp,nextPing;
        bool closed,pinging,inCs,reading,customPing,customReading;
        internal FrameMeter DetachMeter(){var old=counter;counter=null;return old;}
        internal void AttachMeter(FrameMeter existing){counter=existing;}
        uint lastPid;
        FrameMeter counter;
        readonly TextBlock[] labels=new TextBlock[5];
        readonly HudLayout general;
        HudLayout style;
        uint profilePid;
        long nextTick;
        bool sensorBusy;
        readonly System.Collections.Generic.Dictionary<string,TextBlock> sensors=new System.Collections.Generic.Dictionary<string,TextBlock>();
        internal int Mask {get{return style.Mask;}}
        internal bool Due {get{return clock.ElapsedMilliseconds>=nextTick;}}
        internal HudWindow(Settings s){
            config=s;
            Title=L.T("naro.overlay");
            WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;
            Background=Brushes.Transparent;ShowActivated=false;ShowInTaskbar=false;Topmost=true;
            SizeToContent=SizeToContent.WidthAndHeight;IsHitTestVisible=false;
            general=HudLayout.General(s);
            RenderLayout(general);
            SourceInitialized+=(o,e)=>{
                var h=new WindowInteropHelper(this).Handle;
                SetWindowLong(h,-20,GetWindowLong(h,-20)|0x20|0x08000000|0x80);
            };
            Loaded+=(o,e)=>Place();
            SizeChanged+=(o,e)=>Place();
            Closed+=(o,e)=>{closed=true;if(counter!=null)counter.Dispose();};
        }
        void RenderLayout(HudLayout s){
            style=s;
            if((s.Mask&1)==0 && counter!=null){counter.Dispose();counter=null;}
            Array.Clear(values,0,5);Array.Clear(labels,0,5);sensors.Clear();
            var panel=new StackPanel{Orientation=s.Row?Orientation.Horizontal:Orientation.Vertical};
            var names=HudLayout.Names;
            foreach(int i in s.Indices()){
                var label=labels[i]=Ui.Text(names[i],s.Size*.78,"Muted",true);
                label.VerticalAlignment=VerticalAlignment.Center;
                if(!s.Row)label.Width=s.Size*4.2;
                var number=values[i]=Ui.Text("—",s.Size,"Ink",true);
                s.Style(number);number.TextAlignment=TextAlignment.Right;
                number.Width=s.Size*(i==1?4.7:4.1);
                panel.Children.Add(new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(6,2,6,2),Children={label,number}});
            }
            if(config.HudSensors!=null)foreach(var pair in config.HudSensors){
                var item=Ui.Text("—",s.Size,"Ink",true);s.Style(item);sensors[pair.Key]=item;
                panel.Children.Add(new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(6,2,6,2),
                    Children={Ui.Text(pair.Value.Split('·')[0].Trim()+"  ",s.Size*.78,"Muted",true),item}});
            }
            Content=s.Back(panel);
            if(IsLoaded){UpdateLayout();Place();}
        }
        async void ReadSensors(){
            if(sensors.Count==0 || sensorBusy)return;
            sensorBusy=true;
            try{
                var ids=sensors.Keys.ToArray();
                var result=await System.Threading.Tasks.Task.Run(()=>HudSensors.Read(ids));
                if(!closed)foreach(var item in sensors){string reading;item.Value.Text=result.TryGetValue(item.Key,out reading)?reading:"—";}
            }catch{foreach(var item in sensors.Values)item.Text="—";}finally{sensorBusy=false;}
        }
        internal void Place(){
            if(!IsInitialized || closed)return;
            var screen=Platform.GetScreen(style.Screen??config.PanelScreen).Bounds;
            var h=new WindowInteropHelper(this).Handle;
            var rect=Platform.Frame(h);int margin=Math.Min(1000,Math.Max(0,style.Inset));
            int x=(style.Corner&1)==0?screen.Left+margin:screen.Right-rect.Width-margin;
            int y=(style.Corner&2)==0?screen.Top+margin:screen.Bottom-rect.Height-margin;
            Platform.SetWindowPos(h,new IntPtr(-1),Math.Max(screen.Left,Math.Min(x,screen.Right-rect.Width)),Math.Max(screen.Top,Math.Min(y,screen.Bottom-rect.Height)),0,0,0x11);
        }
        internal void RequestMeter(bool elevated){
            if(counter!=null)counter.Dispose();
            counter=new FrameMeter();counter.Start(elevated);
        }
        internal bool NeedsFpsAccess { get { return counter == null || !counter.Elevated || HasAccessError; } }
        internal bool HasAccessError{get{return counter!=null && counter.Read(Platform.ActivePid())<=-2;}}
        async void ReadGame(uint pid){
            if(reading)return;
            reading=true;
            try{
                var numbers=await System.Threading.Tasks.Task.Run(()=>GameStats.Sample(pid));
                if(closed || pid!=lastPid || Platform.ActivePid()!=pid)return;
                if(values[0]!=null && (counter==null || counter.Read(pid)<=0))
                    values[0].Text=numbers[0]>0?numbers[0].ToString():"—";
                if(values[1]!=null && !customPing)values[1].Text=numbers[1]>=0?L.T("latency.ms", numbers[1]):"—";
            }catch{
                if(!closed && pid==lastPid){if(values[0]!=null && (counter==null || counter.Read(pid)<=0))values[0].Text="—";if(values[1]!=null && !customPing)values[1].Text="—";}
            }finally{reading=false;}
        }
        async void ReadCustom(uint pid,System.Drawing.Rectangle region){
            if(customReading)return;
            customReading=true;
            int value=-1;
            try{value=await System.Threading.Tasks.Task.Run(()=>PingZone.Read(region,pid));}catch{}
            finally{customReading=false;}
            if(!closed && values[1]!=null && customPing && lastPid==pid && Platform.ActivePid()==pid)values[1].Text=value<0?"—":L.T("latency.ms", value);
        }
        internal void Update(double[] metrics){
            if(closed)return;
            long now=clock.ElapsedMilliseconds;
            uint pid=Platform.ActivePid();
            if(pid!=profilePid && config.AppLayouts!=null && config.AppLayouts.Count!=0){
                profilePid=pid;
                System.Drawing.Rectangle bounds;
                HudLayout choice=HudLayout.Resolve(config,general,Platform.GameWindow(pid,out bounds));
                if(style!=choice){RenderLayout(choice);nextTick=0;}
            }
            if(now<nextTick)return;
            nextTick=now+Math.Max(1,Math.Min(5,style.Seconds))*1000-60;
            ReadSensors();
            bool cs=config.CsTelemetry && (values[0]!=null || values[1]!=null) && !Platform.TelemetryArea(pid).IsEmpty;
            var region=System.Drawing.Rectangle.Empty;
            if(values[1]!=null && config.PingZones.Count>0){
                System.Drawing.Rectangle window;PingZone zone;
                var app=Platform.GameWindow(pid,out window);
                if(app!=null && config.PingZones.TryGetValue(app,out zone) && zone!=null)region=zone.Map(window);
            }
            bool custom=!region.IsEmpty;
            if(pid!=lastPid || cs!=inCs || custom!=customPing){
                if(values[0]!=null)values[0].Text="—";
                if(values[1]!=null && (cs!=inCs || custom!=customPing || custom)){labels[1].Text=(cs || custom)?"PING":"ICMP";values[1].Text="—";nextPing=0;}
                lastPid=pid;inCs=cs;customPing=custom;
            }
            if(values[0]!=null){
                if(counter==null && config.HudGame)RequestMeter(false);
                int fps=counter==null?-1:counter.Read(pid);
                if(fps>0 || !cs)values[0].Text=fps>0?fps.ToString():fps==-2?L.T("access"):fps==-3?L.T("error"):"—";
            }
            if(cs && ((values[0]!=null && (counter==null || counter.Read(pid)<=0)) || (values[1]!=null && !custom)) && now-stamp>=600){stamp=now;ReadGame(pid);}
            if(custom && now>=nextPing){nextPing=now+1000;ReadCustom(pid,region);}
            if(!custom && !cs && values[1]!=null && !pinging && now>=nextPing){nextPing=now+3000;Measure();}
            PaintMetrics(metrics);
        }
        internal void PaintMetrics(double[] metrics){
            for(int i=0;i<3;i++)if(values[i+2]!=null)values[i+2].Text=metrics[i]<0?"—":metrics[i].ToString("0")+"%";
        }
        async void Measure(){
            pinging=true;
            try{
                using(var ping=new Ping()){
                    var result=await ping.SendPingAsync(config.PingHost,1400);
                    if(!closed && values[1]!=null && !inCs && !customPing)values[1].Text=result.Status==IPStatus.Success?L.T("latency.ms", result.RoundtripTime):"—";
                }
            }catch(Exception){if(!closed && values[1]!=null && !inCs && !customPing)values[1].Text="—";}
            finally{pinging=false;}
        }
    }

    internal sealed partial class NaroWindow {
        HudWindow hud;
        bool meterNotified;
        void SyncHud(bool requestFpsAccess = false){
            FrameMeter retained=null;
            if(hud!=null){
                if(!requestFpsAccess && !quitting && settings.HudEnabled && settings.HudGame && (settings.HudMask&1)!=0)retained=hud.DetachMeter();
                hud.Close();hud=null;
            }
            if(!settings.HudEnabled || quitting || testMode)return;
            try
            {
                hud = new HudWindow(settings);
                hud.AttachMeter(retained);
                if (requestFpsAccess) hud.RequestMeter(true);
                if (!capturing && !(video != null && settings.HideRecording)) hud.Show();
                hud.Update(metrics);
            }
            catch(Exception e){if(hud!=null)hud.Close();hud=null;SetStatus(e.Message);}
        }
    }

    internal sealed partial class PreferencesWindow {
        CheckBox hudOn,hudRow,hudGame,csTelemetry;
        System.Collections.Generic.Dictionary<string,PingZone> zones;
        CheckBox[] channels;
        ComboBox hudSize;
        StackPanel HudOptions(Settings s){
            hudOn=Check(L.T("show.above.other.windows"),s.HudEnabled);
            hudRow=Check(L.T("single.row"),s.HudRow);
            hudGame=Check(L.T("game.fps.via.presentmon"),s.HudGame);
            csTelemetry=Check(L.T("read.the.cs2.telemetry.overlay"),s.CsTelemetry);
            channels=new[]{L.T("frames.per.second"),L.T("in.game.or.icmp.latency"),L.T("cpu"),L.T("gpu"),L.T("memory")}.Select((x,i)=>Check(x,(s.HudMask&(1<<i))!=0)).ToArray();
            hudSize=new ComboBox{ItemsSource=new[]{12,14,16,18,20,24},SelectedItem=s.HudSize};
            var section=Section(L.T("overlay"),hudOn,LayoutOptions(s),hudRow,Field(L.T("text.size"),hudSize));
            foreach(var check in channels)section.Children.Add(check);
            section.Children.Add(hudGame);
            section.Children.Add(csTelemetry);
            zones=new System.Collections.Generic.Dictionary<string,PingZone>(s.PingZones);
            string hotkey;
            s.Hotkeys.TryGetValue("gameping",out hotkey);
            section.Children.Add(Ui.Hint(L.T("other.games")+(string.IsNullOrEmpty(hotkey)?L.T("set.a.shortcut.in.shortcuts"):hotkey)+L.T("in.game.then.select.the.ping")));
            var resetZones=Ui.Button(L.T("overlay.reset.areas", zones.Count),()=>{});
            resetZones.IsEnabled=zones.Count>0;
            resetZones.Click+=(o,e)=>{zones.Clear();resetZones.Content=L.T("areas.will.reset.when.you.save");resetZones.IsEnabled=false;};
            section.Children.Add(resetZones);
            section.Children.Add(Ui.Hint(L.T("fps.access.hint")));
            return section;
        }
        void SaveHud(Settings s){
            s.HudEnabled=hudOn.IsChecked==true;s.Layout=getGeneralLayout();s.HudMask=s.Layout.Mask;
            s.AppLayouts=appLayouts;
            s.HudSensors=sensorChoices.Where(p=>p.Value.IsChecked==true).ToDictionary(p=>p.Key,p=>(string)p.Value.Content);
            if(s.HudEnabled && s.HudMask==0){ShowCategory("overlay");throw new ArgumentException(L.T("select.at.least.one.metric"));}
            s.PingZones=zones;s.CsTelemetry=csTelemetry.IsChecked==true;s.MeterVersion=2;s.HudGame=hudGame.IsChecked==true;s.HudRow=s.Layout.Row;s.HudSize=s.Layout.Size;
            if(s.HudEnabled && s.HudGame && (s.HudMask&1)!=0 && !File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"PresentMon.exe"))){
                ShowCategory("overlay");throw new ArgumentException(L.T("add.presentmon.exe.or.turn.off"));
            }
        }
    }
}
