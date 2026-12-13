using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage;
using Windows.Storage.Streams;
using ZXing;
using ZXing.Common;
using Bitmap = System.Drawing.Bitmap;
using BitmapDecoder = Windows.Graphics.Imaging.BitmapDecoder;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Image = System.Windows.Controls.Image;
using Point = System.Windows.Point;
using Rect = System.Windows.Rect;
using Rectangle = System.Drawing.Rectangle;

namespace Naro
{
    internal static class Capture
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct CursorInfo
        {
            public int Size, Flags;
            public IntPtr Handle;
            public int X, Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IconInfo
        {
            public int IsIcon, HotX, HotY;
            public IntPtr Mask, Color;
        }

        [DllImport("user32.dll")] private static extern bool GetCursorInfo(ref CursorInfo info);
        [DllImport("user32.dll")] private static extern bool GetIconInfo(IntPtr cursor, out IconInfo info);
        [DllImport("user32.dll")] private static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, uint step, IntPtr brush, uint flags);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);

        public static Bitmap Snapshot(Rectangle area, bool cursor)
        {
            var bitmap = new Bitmap(area.Width, area.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            try
            {
                using (Graphics graphics = Graphics.FromImage(bitmap))
                {
                    graphics.CopyFromScreen(area.Location, System.Drawing.Point.Empty, area.Size, CopyPixelOperation.SourceCopy);
                    if (cursor) DrawCursor(graphics, area);
                }
                return bitmap;
            }
            catch { bitmap.Dispose(); throw; }
        }

        private static void DrawCursor(Graphics graphics, Rectangle area)
        {
            var cursor = new CursorInfo { Size = Marshal.SizeOf(typeof(CursorInfo)) };
            if (!GetCursorInfo(ref cursor) || (cursor.Flags & 1) == 0 || !area.Contains(cursor.X, cursor.Y)) return;
            IconInfo icon;
            if (!GetIconInfo(cursor.Handle, out icon)) return;
            try
            {
                IntPtr dc = graphics.GetHdc();
                try { DrawIconEx(dc, cursor.X - area.X - icon.HotX, cursor.Y - area.Y - icon.HotY, cursor.Handle, 0, 0, 0, IntPtr.Zero, 3); }
                finally { graphics.ReleaseHdc(dc); }
            }
            finally
            {
                if (icon.Mask != IntPtr.Zero) DeleteObject(icon.Mask);
                if (icon.Color != IntPtr.Zero) DeleteObject(icon.Color);
            }
        }

        public static BitmapSource ImageFrom(Bitmap bitmap)
        {
            var bits=bitmap.LockBits(new Rectangle(0,0,bitmap.Width,bitmap.Height),ImageLockMode.ReadOnly,
                System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            try{
                var image=BitmapSource.Create(bits.Width,bits.Height,96,96,PixelFormats.Bgr32,null,bits.Scan0,
                    bits.Stride*bits.Height,bits.Stride);
                image.Freeze();
                return image;
            }finally{bitmap.UnlockBits(bits);}
        }

        public static Bitmap Resize(Bitmap source, int width, int height)
        {
            var result = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            using (Graphics graphics = Graphics.FromImage(result))
            {
                graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                graphics.DrawImage(source, 0, 0, width, height);
            }
            return result;
        }

        public static string ReadQr(Bitmap bitmap)
        {
            var reader = new BarcodeReader
            {
                AutoRotate = true,
                Options = new DecodingOptions { TryHarder = true, PossibleFormats = new List<BarcodeFormat> { BarcodeFormat.QR_CODE } }
            };
            reader.Options.TryInverted = true;
            if (Math.Max(bitmap.Width, bitmap.Height) > 1800)
            {
                double scale = 1800.0 / Math.Max(bitmap.Width, bitmap.Height);
                using (Bitmap smaller = Resize(bitmap, Math.Max(1, (int)(bitmap.Width * scale)), Math.Max(1, (int)(bitmap.Height * scale))))
                {
                    var quick = reader.Decode(smaller);
                    if (quick != null) return quick.Text;
                }
            }
            var result = reader.Decode(bitmap);
            return result == null ? null : result.Text;
        }

        public static string[] OcrLanguages()
        {
            return OcrEngine.AvailableRecognizerLanguages.Select(language => language.LanguageTag).ToArray();
        }

        public static async Task<string> Recognize(Bitmap bitmap, string language)
        {
            OcrEngine engine = string.IsNullOrWhiteSpace(language)
                ? OcrEngine.TryCreateFromUserProfileLanguages()
                : OcrEngine.TryCreateFromLanguage(new Language(language));
            if (engine == null) throw new InvalidOperationException(L.T("install.an.ocr.language.pack.in"));
            return await Task.Run(async delegate {
                int max=(int)OcrEngine.MaxImageDimension;
                int side=Math.Max(bitmap.Width,bitmap.Height);
                double scale=Math.Min(max/(double)side,side<1100?2.5:side<1850?1.6:1);
                string best="";
                for(int pass=0;pass<2;pass++){
                    using(var prepared=PrepareText(bitmap,pass==0?scale:Math.Min(1,max/(double)side),pass==0)){
                        var result=await WinRt.Wait<OcrResult>(engine.RecognizeAsync(prepared));
                        string text=string.Join(Environment.NewLine,result.Lines.Select(line=>line.Text));
                        if(TextScore(text)>TextScore(best))best=text;
                        if(result.Lines.Count>0 && text.Count(char.IsLetterOrDigit)>=5 &&
                           result.Lines.SelectMany(line=>line.Words).Average(w=>w.BoundingRect.Height)>=15)break;
                    }
                }
                return best;
            });
        }

        private static int TextScore(string text){
            return text.Count(char.IsLetterOrDigit)*3+text.Count(char.IsPunctuation)-text.Count(char.IsControl);
        }

        // Estimate contrast from the selected area. Keep anti-aliased edges intact.
        private static SoftwareBitmap PrepareText(Bitmap input,double scale,bool enhance){
            int w=Math.Max(1,(int)(input.Width*scale)),h=Math.Max(1,(int)(input.Height*scale));
            using(var scaled=Resize(input,w,h))
            using(var writer=new DataWriter()){
                byte[] gray=new byte[w*h],row=new byte[w*3];
                int[] histogram=new int[256];
                var bits=scaled.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                try{
                    for(int y=0;y<h;y++){
                        Marshal.Copy(IntPtr.Add(bits.Scan0,y*bits.Stride),row,0,row.Length);
                        for(int x=0;x<w;x++){
                            int i=x*3;
                            byte l=(byte)((row[i]*29+row[i+1]*150+row[i+2]*77)>>8);
                            histogram[l]++;gray[y*w+x]=l;
                        }
                    }
                }finally{scaled.UnlockBits(bits);}
                if(enhance){
                    int lo=0,hi=255,n=gray.Length/250;
                    while(lo<255 && (n-=histogram[lo])>=0)lo++;
                    n=gray.Length/250;
                    while(hi>0 && (n-=histogram[hi])>=0)hi--;
                    int dark=histogram.Take((lo+hi)/2+1).Sum();
                    if(hi-lo>=12){
                        var lut=new byte[256];
                        for(int i=0;i<256;i++){
                            int v=Math.Max(0,Math.Min(255,(i-lo)*255/(hi-lo)));
                            lut[i]=(byte)(dark>gray.Length/2?255-v:v);
                        }
                        for(int i=0;i<gray.Length;i++)gray[i]=lut[gray[i]];
                    }
                }
                writer.WriteBytes(gray);
                return SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(),BitmapPixelFormat.Gray8,w,h,BitmapAlphaMode.Ignore);
            }
        }
    }

    internal sealed class AreaPicker : Window
    {
        private readonly Bitmap snapshot;
        private readonly Rectangle screen;
        private readonly Canvas canvas;
        private readonly System.Windows.Shapes.Rectangle outline;
        private readonly TextBlock dimensions;
        private Point origin;
        private bool dragging;
        public Rectangle Selected { get; private set; }

        public AreaPicker(Bitmap snapshot, Rectangle screen, string title)
        {
            this.snapshot = snapshot;
            this.screen = screen;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
            Cursor = Cursors.Cross;
            Width = 400;
            Height = 300;
            WindowStartupLocation = WindowStartupLocation.Manual;
            var grid = new Grid { Background = Brushes.Black, ClipToBounds = true };
            var picture = new Image { Source = Capture.ImageFrom(snapshot), Stretch = Stretch.Fill };
            grid.Children.Add(picture);
            canvas = new Canvas { Background = new SolidColorBrush(Color.FromArgb(42, 0, 0, 0)) };
            grid.Children.Add(canvas);
            outline = new System.Windows.Shapes.Rectangle
            {
                Stroke = new SolidColorBrush(Color.FromRgb(201, 188, 255)), StrokeThickness = 2,
                Fill = new SolidColorBrush(Color.FromArgb(40, 186, 170, 255)), Visibility = Visibility.Collapsed, IsHitTestVisible = false
            };
            dimensions = new TextBlock { Foreground = Brushes.White, Background = Brushes.Black, Padding = new Thickness(7, 3, 7, 3), IsHitTestVisible = false };
            canvas.Children.Add(outline);
            canvas.Children.Add(dimensions);
            var hint = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 20, 0, 0), Background = new SolidColorBrush(Color.FromRgb(20, 18, 30)),
                CornerRadius = new CornerRadius(14), Padding = new Thickness(18, 10, 18, 10), IsHitTestVisible = false,
                Child = new TextBlock { Text = title + L.T("drag.to.select.an.area.esc"), Foreground = Brushes.White, FontSize = 14 }
            };
            grid.Children.Add(hint);
            Content = grid;
            SourceInitialized += (s, e) =>
            {
                IntPtr handle = new WindowInteropHelper(this).Handle;
                Platform.SetWindowPos(handle, new IntPtr(-1), screen.X, screen.Y, screen.Width, screen.Height, 0);
            };
            Loaded += (s, e) =>
            {
                Platform.SetWindowPos(new WindowInteropHelper(this).Handle, new IntPtr(-1), screen.X, screen.Y, screen.Width, screen.Height, 0);
                Activate();
            };
            KeyDown += (s, e) => { if (e.Key == Key.Escape) DialogResult = false; };
            canvas.MouseLeftButtonDown += Start;
            canvas.MouseMove += Move;
            canvas.MouseLeftButtonUp += End;
        }

        private void Start(object sender, MouseButtonEventArgs e)
        {
            origin = e.GetPosition(canvas);
            dragging = true;
            canvas.CaptureMouse();
            outline.Visibility = Visibility.Visible;
            Move(sender, e);
        }

        private Rect Selection(Point current)
        {
            current.X = Math.Max(0, Math.Min(canvas.ActualWidth, current.X));
            current.Y = Math.Max(0, Math.Min(canvas.ActualHeight, current.Y));
            return new Rect(origin, current);
        }

        private void Move(object sender, MouseEventArgs e)
        {
            if (!dragging) return;
            Rect rect = Selection(e.GetPosition(canvas));
            outline.Width = rect.Width;
            outline.Height = rect.Height;
            Canvas.SetLeft(outline, rect.X);
            Canvas.SetTop(outline, rect.Y);
            Rectangle pixels = ToPixels(rect);
            dimensions.Text = pixels.Width + " × " + pixels.Height;
            Canvas.SetLeft(dimensions, Math.Max(0, Math.Min(canvas.ActualWidth - 105, rect.X)));
            Canvas.SetTop(dimensions, Math.Max(0, rect.Y - 25));
        }

        private Rectangle ToPixels(Rect rect)
        {
            double x = snapshot.Width / canvas.ActualWidth;
            double y = snapshot.Height / canvas.ActualHeight;
            return Rectangle.FromLTRB((int)(rect.Left * x), (int)(rect.Top * y),
                Math.Min(snapshot.Width, (int)Math.Ceiling(rect.Right * x)), Math.Min(snapshot.Height, (int)Math.Ceiling(rect.Bottom * y)));
        }

        private void End(object sender, MouseButtonEventArgs e)
        {
            if (!dragging) return;
            dragging = false;
            canvas.ReleaseMouseCapture();
            Selected = ToPixels(Selection(e.GetPosition(canvas)));
            if (Selected.Width >= 5 && Selected.Height >= 5) DialogResult = true;
            outline.Visibility = Visibility.Collapsed;
            dimensions.Text = "";
        }

        public Rectangle DesktopArea
        {
            get { return new Rectangle(screen.X + Selected.X, screen.Y + Selected.Y, Selected.Width, Selected.Height); }
        }
    }

    internal sealed class AviWriter : IDisposable
    {
        private readonly BinaryWriter writer;
        private readonly long frameCount, streamLength, moviSize, moviOrigin;
        private readonly List<KeyValuePair<uint, uint>> index = new List<KeyValuePair<uint, uint>>();

        public AviWriter(Stream output, int width, int height, int fps)
        {
            writer = new BinaryWriter(output, Encoding.ASCII, true);
            Four("RIFF"); writer.Write(0); Four("AVI ");
            Four("LIST"); writer.Write(192); Four("hdrl");
            Four("avih"); writer.Write(56); writer.Write(1000000 / fps);
            writer.Write(0); writer.Write(0); writer.Write(0x10);
            frameCount = output.Position; writer.Write(0);
            writer.Write(0); writer.Write(1); writer.Write(0); writer.Write(width); writer.Write(height);
            for (int i = 0; i < 4; i++) writer.Write(0);
            Four("LIST"); writer.Write(116); Four("strl");
            Four("strh"); writer.Write(56); Four("vids"); Four("MJPG");
            writer.Write(0); writer.Write(0); writer.Write(0); writer.Write(1); writer.Write(fps); writer.Write(0);
            streamLength = output.Position; writer.Write(0);
            writer.Write(0); writer.Write(-1); writer.Write(0);
            writer.Write((short)0); writer.Write((short)0); writer.Write((short)width); writer.Write((short)height);
            Four("strf"); writer.Write(40); writer.Write(40); writer.Write(width); writer.Write(height);
            writer.Write((short)1); writer.Write((short)24); Four("MJPG"); writer.Write(width * height * 3);
            for (int i = 0; i < 4; i++) writer.Write(0);
            Four("LIST"); moviSize = output.Position; writer.Write(0);
            moviOrigin = output.Position; Four("movi");
        }

        public int Count { get { return index.Count; } }
        public long Size { get { return writer.BaseStream.Position; } }

        private void Four(string value) { writer.Write(Encoding.ASCII.GetBytes(value)); }

        public void Add(byte[] jpeg)
        {
            index.Add(new KeyValuePair<uint, uint>((uint)(Size - moviOrigin), (uint)jpeg.Length));
            Four("00dc"); writer.Write(jpeg.Length); writer.Write(jpeg);
            if (jpeg.Length % 2 != 0) writer.Write((byte)0);
        }

        public void Dispose()
        {
            Stream stream = writer.BaseStream;
            long endOfMovie = stream.Position;
            Four("idx1"); writer.Write(index.Count * 16);
            foreach (var frame in index)
            {
                Four("00dc"); writer.Write(0x10); writer.Write(frame.Key); writer.Write(frame.Value);
            }
            long end = stream.Position;
            stream.Position = moviSize; writer.Write((uint)(endOfMovie - moviOrigin));
            stream.Position = frameCount; writer.Write(index.Count);
            stream.Position = streamLength; writer.Write(index.Count);
            stream.Position = 4; writer.Write((uint)(end - 8));
            stream.Position = end;
            writer.Dispose();
        }
    }

    internal sealed class ScreenRecorder : IDisposable
    {
        private readonly CancellationTokenSource stop = new CancellationTokenSource();
        public readonly Task<string> Completion;
        public readonly Stopwatch Clock = Stopwatch.StartNew();

        internal static string EncoderPath()
        {
            string programs=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            return new[]{Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ffmpeg.exe"),
                Path.Combine(programs,"ShareX","ffmpeg.exe"), Path.Combine(programs,"Krita (x64)","bin","ffmpeg.exe")}.FirstOrDefault(File.Exists);
        }

        public ScreenRecorder(Rectangle area, string path, int fps, int maxWidth, bool cursor = true, int level=1)
        {
            Completion = Task.Run(() => Record(area, path, fps, maxWidth, cursor, Math.Max(0,Math.Min(2,level)), stop.Token));
        }

        private static string Record(Rectangle area, string path, int fps, int maxWidth, bool cursor, int level, CancellationToken token)
        {
            double ratio = Math.Min(1, maxWidth / (double)Math.Max(area.Width, area.Height));
            int width = Math.Max(2, (int)(area.Width * ratio) / 2 * 2);
            int height = Math.Max(2, (int)(area.Height * ratio) / 2 * 2);
            if(!path.EndsWith(".avi",StringComparison.OrdinalIgnoreCase)){
                var encoder=EncoderPath();
                if(encoder==null) throw new IOException(L.T("for.h.264.place.ffmpeg.exe"));
                string args=string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "-hide_banner -loglevel error -n -f gdigrab -draw_mouse {0} -framerate {1} -offset_x {2} -offset_y {3} -video_size {4}x{5} -i desktop -an -vf scale={6}:{7}:flags=lanczos -c:v libx264 -preset veryfast -pix_fmt yuv420p -crf {8} ",
                    cursor?1:0,fps,area.X,area.Y,area.Width,area.Height,width,height,new[]{23,17,13}[level]);
                if(path.EndsWith(".mp4")) args+="-movflags +faststart ";
                var info=new ProcessStartInfo(encoder,args+Platform.Quote(path)){UseShellExecute=false,CreateNoWindow=true,
                    RedirectStandardInput=true,RedirectStandardError=true};
                using(var process=Process.Start(info)){
                    var error=process.StandardError.ReadToEndAsync();
                    while(!process.WaitForExit(60)){
                        if(!token.IsCancellationRequested) continue;
                        try{ process.StandardInput.WriteLine("q"); process.StandardInput.Flush(); }catch(IOException){}
                        if(!process.WaitForExit(30000)){process.Kill(); throw new IOException(L.T("the.encoder.did.not.finish.the"));}
                        break;
                    }
                    if(process.ExitCode!=0 || !File.Exists(path) || new FileInfo(path).Length<512)
                        throw new IOException(L.T("ffmpeg.could.not.record.the.video")+error.Result.Trim());
                }
                return path;
            }
            string temp = path + ".partial";
            bool finalized = false;
            try
            {
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read))
                using (var avi = new AviWriter(file, width, height, fps))
                using (var quality = new EncoderParameters(1))
                {
                    var codec = ImageCodecInfo.GetImageEncoders().First(item => item.FormatID == ImageFormat.Jpeg.Guid);
                    quality.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, new long[]{82,92,97}[level]);
                    var clock = Stopwatch.StartNew();
                    do
                    {
                        using (Bitmap frame = Capture.Snapshot(area, cursor))
                        using (Bitmap scaled = frame.Width == width && frame.Height == height ? null : Capture.Resize(frame, width, height))
                        using (var image = new MemoryStream())
                        {
                            (scaled ?? frame).Save(image, codec, quality);
                            byte[] bytes = image.ToArray();
                            int frameTime = (int)(clock.Elapsed.TotalSeconds * fps);
                            int copies = Math.Max(1, frameTime - avi.Count + 1);
                            for (int i = 0; i < copies && avi.Size < 1800000000L; i++) avi.Add(bytes);
                        }
                        if (avi.Size >= 1800000000L) break;
                        int delay = (int)(avi.Count * 1000.0 / fps - clock.Elapsed.TotalMilliseconds);
                        if (delay > 0) token.WaitHandle.WaitOne(delay);
                    }
                    while (!token.IsCancellationRequested);
                }
                finalized = true;
                File.Move(temp, path);
                return path;
            }
            finally
            {
                if (!finalized && File.Exists(temp) && new FileInfo(temp).Length < 512) File.Delete(temp);
            }
        }

        public void Stop() { stop.Cancel(); }
        public void Dispose() { stop.Dispose(); }
    }
}
