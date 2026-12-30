using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

namespace Naro
{
    internal static partial class Platform
    {
        [DllImport("user32.dll")] internal static extern int GetWindowLong(IntPtr h,int index);
        [DllImport("user32.dll")] internal static extern int SetWindowLong(IntPtr h,int index,int value);


        internal static uint OwnerProcess(IntPtr h){uint pid;GetWindowThreadProcessId(h,out pid);return pid;}
        internal static Drawing.Rectangle Frame(IntPtr h)
        {
            Bounds bounds;
            if(!GetWindowRect(h,out bounds))return Drawing.Rectangle.Empty;
            return Drawing.Rectangle.FromLTRB(bounds.Left,bounds.Top,bounds.Right,bounds.Bottom);
        }
    }

    internal sealed class PixelPicker:Forms.Form
    {
        private readonly Drawing.Bitmap pixels;
        private Drawing.Point point;
        internal string Picked;
        internal PixelPicker(Drawing.Bitmap image,Drawing.Rectangle area)
        {
            pixels=image;
            StartPosition=Forms.FormStartPosition.Manual;
            FormBorderStyle=Forms.FormBorderStyle.None;
            AutoScaleMode=Forms.AutoScaleMode.None;
            Bounds=area;TopMost=true;ShowInTaskbar=false;DoubleBuffered=true;
            Cursor=Forms.Cursors.Cross;
            point=PointToClient(Forms.Cursor.Position);
            MouseMove+=(s,e)=>{point=e.Location;Invalidate();};
            MouseDown+=(s,e)=>{
                if(e.Button==Forms.MouseButtons.Left){
                    var color=Pixel(e.Location);
                    Picked=(ModifierKeys&Forms.Keys.Shift)!=0?string.Format("RGB({0}, {1}, {2})",color.R,color.G,color.B):
                        string.Format("#{0:X2}{1:X2}{2:X2}",color.R,color.G,color.B);
                }
                Close();
            };
            KeyDown+=(s,e)=>{if(e.KeyCode==Forms.Keys.Escape)Close();};
        }
        private Drawing.Color Pixel(Drawing.Point p){return pixels.GetPixel(Math.Max(0,Math.Min(pixels.Width-1,p.X)),Math.Max(0,Math.Min(pixels.Height-1,p.Y)));}
        protected override void OnPaint(Forms.PaintEventArgs e)
        {
            var g=e.Graphics;
            g.DrawImageUnscaled(pixels,0,0);
            int x=point.X+235<Width?point.X+18:point.X-235,y=point.Y+185<Height?point.Y+18:point.Y-185;
            g.FillRectangle(Drawing.Brushes.Black,x,y,220,172);
            for(int i=-5;i<=5;i++)for(int j=-5;j<=5;j++)
            using(var paint=new Drawing.SolidBrush(Pixel(new Drawing.Point(point.X+i,point.Y+j))))
                g.FillRectangle(paint,x+55+i*10+50,y+5+j*10+50,10,10);
            g.DrawRectangle(Drawing.Pens.White,x+105,y+55,10,10);
            var c=Pixel(point);
            g.DrawString(string.Format("#{0:X2}{1:X2}{2:X2}",c.R,c.G,c.B),Font,Drawing.Brushes.White,x+83,y+122);
            g.DrawString(L.T("win.colorhelp"),Font,Drawing.Brushes.White,x+6,y+146);
        }
    }

    internal sealed partial class NaroWindow
    {
        private IntPtr previousExternal;
        private sealed class PinFrame { public Window Border;public uint Process; }
        private readonly Dictionary<IntPtr,PinFrame> attached=new Dictionary<IntPtr,PinFrame>();
        private readonly int ownPid=Process.GetCurrentProcess().Id;
        private void ObserveWindow()
        {
            var candidate=Platform.ActiveWindow();
            if(candidate!=IntPtr.Zero && Platform.OwnerProcess(candidate)!=ownPid)previousExternal=candidate;
            if(attached.Count==0)return;
            foreach(var pair in attached.ToArray()){
                var h=pair.Key;
                var frame=pair.Value.Border;
                if(Platform.OwnerProcess(h)!=pair.Value.Process || (Platform.GetWindowLong(h,-20)&8)==0){
                    frame.Close();attached.Remove(h);continue;
                }
                if(Platform.IsIconic(h) || !Platform.IsWindowVisible(h)){frame.Hide();continue;}
                var rect=Platform.Frame(h);
                if(!frame.IsVisible)frame.Show();
                Platform.SetWindowPos(new WindowInteropHelper(frame).Handle,new IntPtr(-1),rect.Left,rect.Top,rect.Width,rect.Height,Platform.NoActivate);
            }
        }
        private void UnpinWindow(IntPtr target)
        {
            var info=attached[target];
            if(Platform.OwnerProcess(target)==info.Process)Platform.SetWindowPos(target,new IntPtr(-2),0,0,0,0,0x13);
            info.Border.Close();attached.Remove(target);
        }
        private void ToggleExternal(IntPtr target)
        {
            if(target==IntPtr.Zero || Platform.OwnerProcess(target)==ownPid || !Platform.IsWindowVisible(target))throw new IOException(L.T("win.choose"));
            if(attached.ContainsKey(target)){UnpinWindow(target);Tell(L.T("win.top"),L.T("win.untop"),true);return;}
            if((Platform.GetWindowLong(target,-20)&8)!=0)throw new IOException(L.T("win.already"));
            if(!Platform.SetWindowPos(target,new IntPtr(-1),0,0,0,0,0x13))throw new IOException(L.T("win.choose"));
            var frame=new Window{Topmost=true,ShowActivated=false,ShowInTaskbar=false,AllowsTransparency=true,
                WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,Background=Brushes.Transparent,IsHitTestVisible=false,
                Content=new Border{BorderThickness=new Thickness(2),BorderBrush=Ui.Brush("AccentInk"),Opacity=.7}};
            frame.SourceInitialized+=(s,e)=>{
                var h=new WindowInteropHelper(frame).Handle;
                Platform.SetWindowLong(h,-20,Platform.GetWindowLong(h,-20)|0x080000a0);
            };
            attached[target]=new PinFrame{Process=Platform.OwnerProcess(target),Border=frame};
            ObserveWindow();
            Tell(L.T("win.top"),L.T("win.pinned"),true);
        }

        private UIElement ToolsPage()
        {
            return Ui.Card(Ui.Stack(Ui.Caption("work",L.T("tools")),Ui.Row(
                Ui.Button(L.T("win.color"),()=>DesktopAction("color",previousExternal)),
                Ui.Button(L.T("win.ruler"),()=>DesktopAction("ruler",previousExternal)),
                Ui.Button(L.T("win.top"),()=>DesktopAction("top",previousExternal)),
                Ui.Button(L.T("win.translate"),()=>TranslationWindow(null)),
                Ui.Button(L.T("preview.title"),ChoosePreview))));
        }
        internal static string DesktopKey(string text)
        {
            string key;
            switch(text.ToLowerInvariant()){
                case "/цвет":case "/color":key="color";break;
                case "/линейка":case "/ruler":key="ruler";break;
                case "/поверх":case "/top":case "/alwaysontop":key="top";break;
                default:return null;
            }
            return key;
        }
        private bool DesktopQuery(string text)
        {
            var key=DesktopKey(text);
            if(key==null)return false;
            const string prefix="win.";
            Offer(L.T(prefix+key),L.T("enter.to.run"),()=>{
                var origin=finderOrigin;CloseFinder(false);DesktopAction(key,origin==handle?previousExternal:origin);
            });
            return true;
        }
        private async void DesktopAction(string key,IntPtr target)
        {
            if(capturing || quitting || dialogDepth!=0)return;
            if(key=="top"){Safe(L.T("win.top"),()=>ToggleExternal(target));return;}
            capturing=true;Collapse(false);Hide();
            try{
                await Task.Delay(150);
                var rect=Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds;
                string result=null;
                using(var bitmap=Capture.Snapshot(rect,false)){
                    if(key=="ruler"){
                        var picker=new AreaPicker(bitmap,rect,L.T("win.ruler"),settings.Animate);
                        if(picker.ShowDialog()==true)result=picker.DesktopArea.Width+" × "+picker.DesktopArea.Height+" px";
                    }else{
                        using(var picker=new PixelPicker(bitmap,rect)){picker.ShowDialog();result=picker.Picked;}
                    }
                }
                if(result!=null){await CopyText(result);Tell(L.T("tools"),result,true);}
            }catch(Exception ex){Tell(L.T("tools"),ex.Message,true);}
            finally{capturing=false;UpdateOverlayVisibility();}
        }
    }
}
