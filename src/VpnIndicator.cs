using System;
using System.Windows;
using System.Windows.Controls;
using System.Linq;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private bool vpnClientRunning;
        private DateTime nextClientCheck;
        private static readonly System.Collections.Generic.HashSet<string> clients =
            new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase) {
                "Happ","v2rayN","nekoray","Hiddify","WireGuard","openvpn-gui","OpenVPNConnect",
                "AmneziaVPN","ProtonVPN","NordVPN","Outline","Clash Verge","clash-verge","Surfshark","Mullvad VPN"
            };
        private static bool VpnClientRunning(){
            bool running=false;
            foreach(var p in System.Diagnostics.Process.GetProcesses())
                using(p) {try{if(!running && clients.Contains(p.ProcessName))running=true;}
                    catch(InvalidOperationException){} catch(System.ComponentModel.Win32Exception){}}
            return running;
        }
        private void UpdateVpnVisibility(){
            if(vpnBadge==null)return;
            bool show=(vpnClientRunning || vpnUp || vpnToggling) && video==null && voice==null && !voiceProcessing && !settings.Quiet;
            vpnBadge.Visibility=show?Visibility.Visible:Visibility.Collapsed;
            logoRow.Children[1].Visibility=show?Visibility.Collapsed:Visibility.Visible;
        }
        private Button vpnBadge;
        private TextBlock vpnBadgeLabel;
        private DateTime countryRetry;
        private int countryGeneration;
        private string countryCode;
        private string observedVpnClient, observedVpnCountry, pendingVpnConnection;
        private bool observedVpnUp;
        private bool fetchingCountry, vpnUp;
        private readonly System.Windows.Shapes.Path vpnSpinner=new System.Windows.Shapes.Path {
            Data=System.Windows.Media.Geometry.Parse("M 6,1 A 5,5 0 1 1 1,6"),
            StrokeThickness=1.6, Width=12, Height=12, Margin=new Thickness(0,0,4,0),
            RenderTransformOrigin=new Point(.5,.5), RenderTransform=new System.Windows.Media.RotateTransform(),
            Visibility=Visibility.Collapsed
        };
        private void VpnBusy(bool busy){
            vpnToggling=busy;UpdateVpnVisibility();PaintSwitches();
            vpnSpinner.Stroke=Ui.Brush("AccentInk");
            vpnSpinner.Visibility=busy?Visibility.Visible:Visibility.Collapsed;
            vpnBadgeLabel.FontSize=busy?10:11;
            vpnSpinner.RenderTransform.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty,
                busy?new System.Windows.Media.Animation.DoubleAnimation(0,360,TimeSpan.FromMilliseconds(850)){
                    RepeatBehavior=System.Windows.Media.Animation.RepeatBehavior.Forever}:null);
        }
        private Button VpnIndicator(){
            vpnBadge=Ui.Button(L.T("vpn.status"),()=>Navigate("system","controls"));
            vpnBadge.Visibility=Visibility.Collapsed;
            vpnBadge.Background=System.Windows.Media.Brushes.Transparent;
            vpnBadge.Margin=new Thickness(-5,0,0,0);
            vpnBadge.Padding=new Thickness(3);
            vpnBadge.MinHeight=33;
            vpnBadgeLabel=Ui.Text("VPN  ·  …",11,"Muted",true);
            vpnBadge.Content=new StackPanel{Orientation=Orientation.Horizontal,Children={vpnSpinner,vpnBadgeLabel}};
            return vpnBadge;
        }

        private void ObserveVpn(string client, bool active)
        {
            bool changed = observedVpnClient == client && observedVpnUp != active;
            if (observedVpnClient != client)
            {
                observedVpnCountry = null;
                pendingVpnConnection = null;
            }
            observedVpnClient = client;
            observedVpnUp = active;
            if (!changed || !settings.NotifyVpn) return;
            if (active)
            {
                observedVpnCountry = null;
                if (settings.GeoVpn && !testMode) pendingVpnConnection = client;
                else NotifyVpnTransition(true, client, null);
                return;
            }
            CompleteVpnConnectionNotice(null);
            NotifyVpnTransition(false, client, observedVpnCountry);
            observedVpnCountry = null;
        }

        private void NotifyVpnTransition(bool connected, string client, string code)
        {
            if (!settings.NotifyVpn) return;
            string description = code == null || !settings.GeoVpn ? client : client + " · " + new RegionInfo(code).DisplayName;
            Tell(connected ? "vpn.notice.connected" : "vpn.notice.disconnected",description,true);
        }

        private void CompleteVpnConnectionNotice(string code)
        {
            string client = pendingVpnConnection;
            pendingVpnConnection = null;
            if (client != null) NotifyVpnTransition(true,client,code);
        }

        private void SetVpnState(bool active,string key,string text,string confirmedClient = null){
            if (confirmedClient != null) ObserveVpn(confirmedClient,active);
            else if (key == null && pendingVpnConnection != null) CompleteVpnConnectionNotice(null);
            vpnState=text;
            if(vpnUp!=active || vpnFingerprint!=key){
                countryGeneration++;
                fetchingCountry=false; countryCode=null;
                countryRetry=DateTime.MinValue;
            }
            vpnUp=active;vpnFingerprint=key;UpdateVpnVisibility();
            vpnBadgeLabel.Text=active ? "VPN  ·  "+(countryCode??L.T("on.3")) : key==null ? "VPN  ·  ?" : L.T("vpn.off");
            vpnBadgeLabel.Foreground=Ui.Brush(active?"AccentInk":"Muted");
            vpnBadge.ToolTip=text+(countryCode==null?"":L.T("exit.country")+new RegionInfo(countryCode).DisplayName);
            if(!testMode && active && settings.GeoVpn && !fetchingCountry && DateTime.UtcNow>=countryRetry)
                FetchCountry(countryGeneration);
        }

        private async void FetchCountry(int generation){
            fetchingCountry=true;
            string result=null;
            try{
                await Task.Delay(850);
                if(generation!=countryGeneration || quitting)return;
                result=await network.ExitCountry();
            }catch(Exception){}
            if(generation!=countryGeneration || quitting)return;
            countryCode=result;
            if (result != null && observedVpnUp) observedVpnCountry = result;
            CompleteVpnConnectionNotice(result);
            countryRetry=DateTime.UtcNow.AddMinutes(result==null?2:10);
            fetchingCountry=false;
            SetVpnState(vpnUp,vpnFingerprint,vpnState);
        }
    }

    internal sealed partial class NetworkServices
    {
        internal async Task<string> ExitCountry(){
            using(var limit=new CancellationTokenSource(5500))
            using(var response=await http.GetAsync("https://www.cloudflare.com/cdn-cgi/trace",limit.Token)){
                response.EnsureSuccessStatusCode();
                var line=(await response.Content.ReadAsStringAsync()).Split('\n').FirstOrDefault(s=>s.StartsWith("loc="));
                if(line==null)return null;
                string code=line.Substring(4).Trim();
                return code.Length==2 ? new RegionInfo(code).TwoLetterISORegionName : null;
            }
        }
    }
}
