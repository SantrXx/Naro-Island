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
        private Button vpnBadge;
        private TextBlock vpnBadgeLabel;
        private DateTime countryRetry;
        private int countryGeneration;
        private string countryCode;
        private bool fetchingCountry, vpnUp;
        private readonly System.Windows.Shapes.Path vpnSpinner=new System.Windows.Shapes.Path {
            Data=System.Windows.Media.Geometry.Parse("M 6,1 A 5,5 0 1 1 1,6"),
            StrokeThickness=1.6, Width=12, Height=12, Margin=new Thickness(0,0,4,0),
            RenderTransformOrigin=new Point(.5,.5), RenderTransform=new System.Windows.Media.RotateTransform(),
            Visibility=Visibility.Collapsed
        };
        private void VpnBusy(bool busy){
            vpnToggling=busy;PaintSwitches();
            vpnSpinner.Stroke=Ui.Brush("Accent");
            vpnSpinner.Visibility=busy?Visibility.Visible:Visibility.Collapsed;
            vpnBadgeLabel.FontSize=busy?10:11;
            vpnSpinner.RenderTransform.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty,
                busy?new System.Windows.Media.Animation.DoubleAnimation(0,360,TimeSpan.FromMilliseconds(850)){
                    RepeatBehavior=System.Windows.Media.Animation.RepeatBehavior.Forever}:null);
        }
        private Button VpnIndicator(){
            vpnBadge=Ui.Button(L.T("vpn.status"),()=>Navigate("system","controls"));
            vpnBadge.Width=83;
            vpnBadge.Padding=new Thickness(3);
            vpnBadge.MinHeight=33;
            vpnBadgeLabel=Ui.Text("VPN  ·  …",11,"Muted",true);
            vpnBadge.Content=new StackPanel{Orientation=Orientation.Horizontal,Children={vpnSpinner,vpnBadgeLabel}};
            return vpnBadge;
        }

        private void SetVpnState(bool active,string key,string text){
            vpnState=text;
            if(vpnUp!=active || vpnFingerprint!=key){
                countryGeneration++;
                fetchingCountry=false; countryCode=null;
                countryRetry=DateTime.MinValue;
            }
            vpnUp=active;vpnFingerprint=key;
            vpnBadgeLabel.Text=active ? "VPN  ·  "+(countryCode??L.T("on.3")) : key==null ? "VPN  ·  ?" : L.T("vpn.off");
            vpnBadgeLabel.Foreground=Ui.Brush(active?"Mint":"Muted");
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
