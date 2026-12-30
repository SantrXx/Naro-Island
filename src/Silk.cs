using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices;
using Drawing=System.Drawing;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private static Color Shade(Color c,byte level,double weight)
        {
            return Color.FromRgb((byte)(level+(c.R-level)*weight),(byte)(level+(c.G-level)*weight),(byte)(level+(c.B-level)*weight));
        }

        private void ApplyPalette(Color c)
        {
            SetColor("Accent", c);
            SetColor("AccentSurface", Shade(c,18,.18));
            SetColor("AccentEdge", Shade(c,52,.26));
            SetColor("OnAccent", .2126*c.R+.7152*c.G+.0722*c.B < 140 ? Colors.White : Color.FromRgb(12,11,16));
            SetColor("AccentInk", VisibleAccent(c));
            SetColor("KeyInk", Shade(c,189,.23));
            SetColor("KeySurface", Shade(c,22,.036));
            SetColor("KeyHighlight", Shade(VisibleAccent(c),24,.27));
            SetWash("Raised", Wash(Shade(c,38,.07),Shade(c,33,.05),144,36));
            SetWash("Card", Wash(Shade(c,23,.055),Shade(c,18,.015),384,112));
            SetWash("ShelfBackground", Wash(Shade(c,19,.055),Shade(c,13,.015),448,100));
            SetWash("FolderFill", Wash(Shade(c,65,.66),Shade(c,23,.36),40,24));
            SetWash("Player", Wash(Shade(c,17,.14),Shade(c,20,.035),448,96));
            SetWash("ClockWash", DefaultClock(c));
            cat.SetTile(Ui.Brush("Accent"));
            if (tray != null) ApplyIcon();
        }

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr icon);

        private static Drawing.Icon AppIcon(Drawing.Size size)
        {
            var color=((SolidColorBrush)Ui.Brush("Accent")).Color;
            Drawing.Icon next;
            using(var stream=System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("Naro.Icon"))
            using(var source=new Drawing.Icon(stream,size.Width,size.Height))
            using(var bitmap=source.ToBitmap())
            {
                if(color == Color.FromRgb(186,170,255)){
                    next=(Drawing.Icon)source.Clone();
                } else {
                // Use the native small ICO frame and retain its original alpha mask.
                for(int y=0;y<bitmap.Height;y++)for(int x=0;x<bitmap.Width;x++){
                    var p=bitmap.GetPixel(x,y);
                    if(p.A==0 || p.B-p.G<10 || p.B<25)continue;
                    double amount=Math.Min(1,(p.B-p.G-7)/40.0);
                    bitmap.SetPixel(x,y,Drawing.Color.FromArgb(p.A,
                        (int)(p.R*(1-amount)+p.B*amount*color.R/255),
                        (int)(p.G*(1-amount)+p.B*amount*color.G/255),
                        (int)(p.B*(1-amount)+p.B*amount*color.B/255)));
                }
                    var handle=bitmap.GetHicon();
                    try{
                        using(var icon=Drawing.Icon.FromHandle(handle))next=(Drawing.Icon)icon.Clone();
                    }finally{DestroyIcon(handle);}
                }
            }
            return next;
        }
        private void ApplyIcon()
        {
            var next=AppIcon(System.Windows.Forms.SystemInformation.SmallIconSize);
            var previous=trayIcon;
            trayIcon=next;
            if(tray!=null)tray.Icon=next;
            Icon=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(next.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
            if(previous!=null)previous.Dispose();
        }

        private string cachedImage;
        private Brush clockPhoto;
        private Brush ClockBackdrop(string data)
        {
            if(string.IsNullOrEmpty(data))return Ui.Brush("ClockWash");
            if(data!=cachedImage){
                cachedImage=data;
                clockPhoto=ReadPhoto(data);
            }
            return clockPhoto??Ui.Brush("Card");
        }

        internal static ImageBrush DefaultClock(Color accent)
        {
            return Wash(Shade(accent,17,.048),Shade(accent,13,.025),640,96,Shade(accent,24,.135));
        }

        internal static Brush ReadPhoto(string data)
        {
            try{
                using(var stream=new MemoryStream(Convert.FromBase64String(data))){
                    var image=new BitmapImage();
                    image.BeginInit();image.StreamSource=stream;image.CacheOption=BitmapCacheOption.OnLoad;
                    image.DecodePixelWidth=1600;image.EndInit();
                    var brush=new ImageBrush(image){Stretch=Stretch.UniformToFill,Opacity=.48};
                    brush.Freeze();return brush;
                }
            }catch(Exception){return null;}
        }

        internal static string PreparePhoto(string file){
            using(var photo=OpenPhoto(file))return EncodeCrop(photo,0,0,1,1,340);
        }
        internal static Drawing.Bitmap OpenPhoto(string file){
            using(var photo=Drawing.Image.FromFile(file)){
                if(Array.IndexOf(photo.PropertyIdList,274)>=0){
                    var rotation=new[]{0,0,4,2,6,5,1,7,3};
                    int index=photo.GetPropertyItem(274).Value[0];
                    if(index<rotation.Length)photo.RotateFlip((Drawing.RotateFlipType)rotation[index]);
                }
                double ratio=Math.Min(1,3200.0/Math.Max(photo.Width,photo.Height));
                return new Drawing.Bitmap(photo,Math.Max(1,(int)(photo.Width*ratio)),Math.Max(1,(int)(photo.Height*ratio)));
            }
        }
        internal static string EncodeCrop(Drawing.Bitmap photo,double left,double top,double width,double height,int outputHeight){
            using(var canvas=new Drawing.Bitmap(1600,outputHeight))
            using(var graphics=Drawing.Graphics.FromImage(canvas))
            using(var output=new MemoryStream()){
                graphics.Clear(Drawing.Color.Black);
                graphics.InterpolationMode=Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                graphics.DrawImage(photo,new Drawing.Rectangle(0,0,1600,outputHeight),
                    (float)(left*photo.Width),(float)(top*photo.Height),(float)(width*photo.Width),(float)(height*photo.Height),Drawing.GraphicsUnit.Pixel);
                canvas.Save(output,Drawing.Imaging.ImageFormat.Jpeg);
                return Convert.ToBase64String(output.ToArray());
            }
        }
    }

    internal sealed partial class PreferencesWindow
    {
        private string CropClock(string file){
            using(var photo=NaroWindow.OpenPhoto(file)){
                int panel;
                if(!int.TryParse(width.Text,out panel))panel=current.Width;
                double aspect=(Math.Min(800,Math.Max(440,panel))-44)/82.0;
                var frame=new Border{Width=466,Height=466/aspect,CornerRadius=new CornerRadius(14),Cursor=System.Windows.Input.Cursors.SizeAll};
                var zoom=new Slider{Minimum=1,Maximum=5,Value=1,Margin=new Thickness(0,15,0,14)};
                var image=new BitmapImage();
                using(var stream=new MemoryStream()){
                    photo.Save(stream,Drawing.Imaging.ImageFormat.Png);stream.Position=0;
                    image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.StreamSource=stream;image.EndInit();
                }
                var brush=new ImageBrush(image){ViewboxUnits=BrushMappingMode.RelativeToBoundingBox,Stretch=Stretch.Fill,Opacity=.65};
                frame.Background=brush;
                var label=Ui.Text(DateTime.Now.ToString("HH:mm"),30,"Ink",true);
                label.VerticalAlignment=VerticalAlignment.Center;label.Margin=new Thickness(12,0,0,0);frame.Child=label;
                double x=.5,y=.5;
                Action update=()=>{
                    double ratio=aspect*photo.Height/photo.Width;
                    double w=Math.Min(1,ratio)/zoom.Value,h=Math.Min(1,1/ratio)/zoom.Value;
                    x=Math.Max(w/2,Math.Min(1-w/2,x));y=Math.Max(h/2,Math.Min(1-h/2,y));
                    brush.Viewbox=new Rect(x-w/2,y-h/2,w,h);
                };
                Point last=new Point();
                frame.MouseLeftButtonDown+=(s,e)=>{last=e.GetPosition(frame);frame.CaptureMouse();};
                frame.MouseLeftButtonUp+=(s,e)=>frame.ReleaseMouseCapture();
                frame.MouseMove+=(s,e)=>{
                    if(!frame.IsMouseCaptured)return;
                    var point=e.GetPosition(frame);
                    x-=(point.X-last.X)*brush.Viewbox.Width/frame.Width;
                    y-=(point.Y-last.Y)*brush.Viewbox.Height/frame.Height;
                    last=point;update();
                };
                frame.MouseWheel+=(s,e)=>zoom.Value=Math.Max(1,Math.Min(5,zoom.Value+e.Delta/600.0));
                zoom.ValueChanged+=(s,e)=>update();update();
                var dialog=new Window{Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                    WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,SizeToContent=SizeToContent.WidthAndHeight,
                    Background=Brushes.Black,ShowInTaskbar=false,Title=L.T("clock.background")};
                var cancel=Ui.Button(L.T("cancel"),()=>dialog.DialogResult=false);cancel.IsCancel=true;
                var done=Ui.Primary(L.T("crop.apply"),()=>dialog.DialogResult=true);done.IsDefault=true;
                var title=Ui.Text(L.T("clock.background"),18,"Ink",true);
                var hint=Ui.Hint(L.T("crop.move"));hint.Margin=new Thickness(0,7,0,14);
                var buttons=Ui.Row(Ui.Button(L.T("crop.center"),()=>{x=y=.5;zoom.Value=1;update();}),cancel,done);
                buttons.HorizontalAlignment=HorizontalAlignment.Right;
                dialog.Content=new Border{Padding=new Thickness(20),BorderBrush=Ui.Brush("Edge"),BorderThickness=new Thickness(1),
                    Child=Ui.Stack(title,hint,frame,zoom,buttons)};
                if(dialog.ShowDialog()!=true)return null;
                Rect box=brush.Viewbox;
                return NaroWindow.EncodeCrop(photo,box.X,box.Y,box.Width,box.Height,(int)Math.Round(1600/aspect));
            }
        }

        private string clockImage;
        private Panel ClockPicker(string initial)
        {
            clockImage=initial;
            var preview=new Border{Height=74,CornerRadius=new CornerRadius(12),Margin=new Thickness(0,0,0,8),
                Padding=new Thickness(14,0,14,0),Child=Ui.Text(DateTime.Now.ToString("HH:mm"),32,"Ink",true)};
            ((TextBlock)preview.Child).VerticalAlignment=VerticalAlignment.Center;
            var reset=Ui.Button(L.T("default"),()=>{clockImage=null;preview.Background=null;});
            Action refresh=()=>{
                reset.IsEnabled=!string.IsNullOrEmpty(clockImage);
                if(reset.IsEnabled){preview.Background=NaroWindow.ReadPhoto(clockImage)??Ui.Brush("Card");return;}
                Color c=((SolidColorBrush)Ui.Brush("Accent")).Color;
                string code=AccentHex();
                if(code!=null)c=(Color)ColorConverter.ConvertFromString(code);
                preview.Background=NaroWindow.DefaultClock(c);
            };
            reset.Click+=(s,e)=>refresh();
            accent.TextChanged+=(s,e)=>{if(string.IsNullOrEmpty(clockImage))refresh();};
            var choose=Ui.Button(L.T("clock.pick"),()=>{
                var picker=new Microsoft.Win32.OpenFileDialog{Filter="PNG, JPEG, BMP|*.png;*.jpg;*.jpeg;*.bmp"};
                if(picker.ShowDialog(this)!=true)return;
                try{var result=CropClock(picker.FileName);if(result!=null){clockImage=result;refresh();}}
                catch(Exception){MessageBox.Show(this,L.T("clock.error"),L.T("clock.background"));}
            });
            refresh();
            var title=Ui.Text(L.T("clock.background"),13);
            title.Margin=new Thickness(0,8,0,7);
            return Ui.Stack(title,preview,Ui.Row(choose,reset));
        }
    }
}
