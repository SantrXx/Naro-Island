using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using NAudio.CoreAudioApi;
using Forms=System.Windows.Forms;

namespace Naro {
    internal enum BluetoothState { Checking, On, Off, Unavailable, Error }
    internal sealed partial class NaroWindow {
        Button speakerKey,micKey,vpnSwitch,radioSwitch,hudKey;
        Border battery;
        TextBlock percent;
        Border charge;
        static void SetAction(Button b,string title,bool enabled){
            b.Content=title;b.IsEnabled=enabled;AutomationProperties.SetName(b,title);
        }
        void PaintSwitches(){
            if(vpnLabel!=null && vpnSwitch!=null){
                bool known=vpnFingerprint!=null;
                SetAction(vpnSwitch,vpnToggling?L.T("please.wait"):!known?L.T("check.vpn"):vpnUp?L.T("disconnect.vpn"):L.T("connect.vpn"),!vpnToggling);
            }
            if(bluetoothLabel!=null && radioSwitch!=null){
                bool on=bluetooth==BluetoothState.On,known=on || bluetooth==BluetoothState.Off;
                SetAction(radioSwitch,bluetoothBusy?L.T("please.wait"):!known?L.T("check"):on?L.T("turn.bluetooth.off"):L.T("turn.bluetooth.on"),!bluetoothBusy);
                radioSwitch.FontSize=12;radioSwitch.Padding=new Thickness(5,3,5,3);
            }
        }
        static string BluetoothLabel(BluetoothState value)
        {
            switch (value)
            {
                case BluetoothState.On: return L.T("on");
                case BluetoothState.Off: return L.T("off");
                case BluetoothState.Unavailable: return L.T("no.adapter");
                case BluetoothState.Error: return L.T("bluetooth.status.unavailable");
                default: return L.T("checking");
            }
        }
        void ToggleHud(bool fpsButton = false)
        {
            Safe(L.T("overlay"), () =>
            {
                bool wasEnabled = settings.HudEnabled;
                bool wasGame = settings.HudGame;
                int oldMask = settings.HudMask;
                bool requestAccess = fpsButton && NeedsFpsAccess;
                settings.HudEnabled = !wasEnabled || requestAccess;
                if (settings.HudMask == 0) settings.HudMask = 31;
                if (requestAccess)
                {
                    settings.HudGame = true;
                    settings.HudMask |= 1;
                    meterNotified = false;
                }
                try { store.Write("settings.json", settings); }
                catch
                {
                    settings.HudEnabled = wasEnabled;
                    settings.HudGame = wasGame;
                    settings.HudMask = oldMask;
                    throw;
                }
                SyncHud(requestAccess);
                PaintHudKey();
            });
        }

        private bool NeedsFpsAccess
        {
            get { return !settings.HudEnabled || !settings.HudGame || (settings.HudMask & 1) == 0 || hud == null || hud.NeedsFpsAccess; }
        }

        void PaintHudKey(){
            if(hudKey==null)return;
            hudKey.Background=settings.HudEnabled?Ui.Brush("AccentSurface"):Brushes.Transparent;
            hudKey.Content=Surface.Glyph("chart",settings.HudEnabled?"AccentInk":"Muted",18);
            hudKey.ToolTip=L.T(NeedsFpsAccess?"fps.enable.access":"overlay.hide");
            AutomationProperties.SetName(hudKey,(string)hudKey.ToolTip);
        }
        static bool AudioMute(DataFlow flow,bool? muted,bool flip){
            using(var devices=new MMDeviceEnumerator())
            using(var endpoint=devices.GetDefaultAudioEndpoint(flow,Role.Multimedia)){
                var volume=endpoint.AudioEndpointVolume;
                if(flip || muted.HasValue)volume.Mute=muted??!volume.Mute;
                return volume.Mute;
            }
        }
        Button AudioButton(DataFlow flow){
            var b=Small("",flow==DataFlow.Render?L.T("sound"):L.T("microphone"),()=>Safe(L.T("sound"),()=>{
                AudioMute(flow,null,true);audioRevision++;RefreshOverview();
            }));
            b.Margin=new Thickness(0,0,3,0);
            AttachAudioMenu(b, flow);
            return b;
        }
        static void PaintAudio(Button button,DataFlow flow,bool? muted){
            var input=flow==DataFlow.Capture;
            string label=(muted==null?L.T("unavailable"):muted.Value?L.T("turn.on"):L.T("turn.off"))+(input?L.T("microphone.2"):L.T("sound.2"))+L.T("right.click.for.devices");
            if(button.ToolTip as string==label)return;
            button.ToolTip=label;AutomationProperties.SetName(button,label);
            bool off=muted==true;
            var grid=new Grid{Width=19,Height=19};
            var icon=Surface.Glyph(input?"voice":"volume",off?"AccentInk":"Ink",18);
            icon.HorizontalAlignment=HorizontalAlignment.Center;grid.Children.Add(icon);
            if(off)grid.Children.Add(new System.Windows.Shapes.Line{X1=1,Y1=18,X2=18,Y2=1,Stroke=Ui.Brush("AccentInk"),StrokeThickness=2});
            button.Content=grid;
            button.Background=off?Ui.Brush("AccentSurface"):Brushes.Transparent;
        }
        internal static int BatteryValue(Forms.BatteryChargeStatus status,float level){
            return (status&Forms.BatteryChargeStatus.NoSystemBattery)!=0 || status==Forms.BatteryChargeStatus.Unknown ||
                float.IsNaN(level) || level<0 || level>1 ? -1 : (int)Math.Round(level*100);
        }
        static int ReadBattery(){
            var p=Forms.SystemInformation.PowerStatus;
            return BatteryValue(p.BatteryChargeStatus,p.BatteryLifePercent);
        }
        void PaintBattery(int level){
            battery.Visibility=level<0?Visibility.Collapsed:Visibility.Visible;
            if(level<0)return;
            percent.Text=level+"%";
            charge.Width=17*level/100.0;
            charge.Background=Ui.Brush(level<=15?"Red":"Mint");
            battery.ToolTip=BatteryLabel();
        }
        UIElement ClockRow(){
            charge=new Border{HorizontalAlignment=HorizontalAlignment.Left,CornerRadius=new CornerRadius(1)};
            percent=Single("",12,"Ink");
            var cell=new Border{Width=23,Height=13,BorderBrush=Ui.Brush("Muted"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(3),Padding=new Thickness(2),Child=charge};
            battery=new Border{CornerRadius=new CornerRadius(8),Padding=new Thickness(7,4,7,4),Background=Ui.Brush("Card"),VerticalAlignment=VerticalAlignment.Center,
                Child=Ui.Row(cell,new Border{Width=2,Height=5,Background=Ui.Brush("Muted"),Margin=new Thickness(1,0,6,0)},percent)};
            PaintBattery(ReadBattery());
            clockHome.VerticalAlignment=VerticalAlignment.Center;
            dateLabel.Margin=new Thickness(2,-3,0,3);
            battery.Margin=new Thickness(10,0,0,0);
            var time=Ui.Stack(new StackPanel { Orientation=Orientation.Horizontal, Children={clockHome,battery} },dateLabel);
            time.HorizontalAlignment=HorizontalAlignment.Left;
            time.MinWidth=132;
            time.Margin=new Thickness(14,0,0,0);
            var row=new DockPanel { VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(0,-3,6,0) };
            row.Children.Add(time);
            if(settings.ShowWeather) row.Children.Add(WeatherCard());
            return new Border { Background=ClockBackdrop(settings.ClockImage), CornerRadius=new CornerRadius(14),
                BorderThickness=new Thickness(0),
                Height=82, Margin=new Thickness(0,0,0,9), Child=row };
        }
    }
}
