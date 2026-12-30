using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using Forms=System.Windows.Forms;

namespace Naro {
    public sealed class PingZone {
        public double X{get;set;} public double Y{get;set;}
        public double Width{get;set;} public double Height{get;set;}
        public static PingZone From(Rectangle region,Rectangle frame){
            if(!frame.Contains(region) || region.Width<5 || region.Height<5 || region.Width>500 || region.Height>160)
                throw new ArgumentException(L.T("select.just.the.ping.number.in"));
            return new PingZone{X=(region.X-frame.X)/(double)frame.Width,Y=(region.Y-frame.Y)/(double)frame.Height,
                Width=region.Width/(double)frame.Width,Height=region.Height/(double)frame.Height};
        }
        public Rectangle Map(Rectangle frame){
            var box=new Rectangle(frame.X+(int)Math.Round(X*frame.Width),frame.Y+(int)Math.Round(Y*frame.Height),
                (int)Math.Round(Width*frame.Width),(int)Math.Round(Height*frame.Height));
            return frame.Contains(box) && box.Width>=5 && box.Width<=750 && box.Height>=5 && box.Height<=240?box:Rectangle.Empty;
        }
        internal static int Parse(string text){
            var match=Regex.Match(text.Trim(),@"^(?:(?:пинг|ping|latency)\s*[:=]?\s*)?([0-9]{1,4})\s*(?:ms|мс|mc)?$",RegexOptions.IgnoreCase);
            return match.Success?int.Parse(match.Groups[1].Value):-1;
        }
        internal static async Task<int> Read(Rectangle region,uint pid){
            if(Platform.ActivePid()!=pid || region.IsEmpty)return -1;
            using(var image=Capture.Snapshot(region,false)){
                int w=Math.Min(1400,image.Width*3),h=Math.Min(480,image.Height*3);
                using(var scaled=Capture.Resize(image,w,h))
                    return Parse(await Capture.Recognize(scaled,""));
            }
        }
    }
    internal static partial class Platform {
        internal static string GameWindow(uint pid,out Rectangle frame){
            frame=Rectangle.Empty;
            try{
                IntPtr h=GetForegroundWindow();uint id;GetWindowThreadProcessId(h,out id);
                Bounds b;
                if(id!=pid || id==0 || !GetWindowRect(h,out b))return null;
                using(var app=Process.GetProcessById((int)id)){
                    frame=Rectangle.FromLTRB(b.Left,b.Top,b.Right,b.Bottom);
                    return app.ProcessName.ToLowerInvariant();
                }
            }catch{return null;}
        }
    }
    internal sealed partial class NaroWindow {
        private async Task ChoosePingZone(){
            if(capturing || quitting || dialogDepth>0 || video!=null)return;
            Rectangle frame;
            var name=Platform.GameWindow(Platform.ActivePid(),out frame);
            if(name==null || name=="naro" || name=="explorer" || frame.IsEmpty){
                Tell(L.T("ping"),L.T("switch.to.the.game.and.press"),true);return;
            }
            capturing=true;
            Collapse(false);Hide();if(hud!=null)hud.Hide();
            try{
                await Task.Delay(150);
                var screen=Forms.Screen.FromRectangle(frame).Bounds;
                using(var snapshot=Capture.Snapshot(screen,false)){
                    var picker=new AreaPicker(snapshot,screen,L.T("select.just.the.ping.number"),settings.Animate);
                    if(picker.ShowDialog()!=true)return;
                    var zone=PingZone.From(picker.DesktopArea,frame);
                    var zones=new Dictionary<string,PingZone>(settings.PingZones);
                    zones[name]=zone;
                    var old=settings.PingZones;
                    settings.PingZones=zones;
                    try{store.Write("settings.json",settings);}catch{settings.PingZones=old;throw;}
                    Tell(L.T("ping"),L.T("area.saved")+name,true);
                }
            }catch(Exception e){Tell(L.T("ping"),e.Message,true);}
            finally{
                capturing=false;
                if(hud!=null && !quitting)hud.Show();
                UpdateOverlayVisibility();
            }
        }
    }
}
