using System;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private Color manualAccent;
        private Color? appliedAccent;

        private void SyncArtworkTheme()
        {
            Color next = settings.FollowArtwork && isPlaying && albumColor.HasValue
                ? VisibleAccent(albumColor.Value) : manualAccent;
            if (next == appliedAccent) return;
            ApplyPalette(next);
            appliedAccent = next;
            if (activeNotice != null) PaintNotice();
        }

        // WPF freezes plain application resources. Bind to a mutable source so a
        // change can reach already displayed controls without rebuilding the page.
        private readonly System.Collections.Generic.Dictionary<string, Brush> paintSources =
            new System.Collections.Generic.Dictionary<string, Brush>();

        private void SetColor(string name, Color color)
        {
            Brush existing;
            if (paintSources.TryGetValue(name, out existing))
            {
                ((SolidColorBrush)existing).Color = color;
                return;
            }
            var source = new SolidColorBrush(color);
            paintSources.Add(name, source);
            var brush = new SolidColorBrush(color);
            BindingOperations.SetBinding(brush, SolidColorBrush.ColorProperty, new Binding("Color") { Source = source });
            Application.Current.Resources[name] = brush;
        }

        private void SetWash(string name, ImageBrush wash)
        {
            Brush existing;
            if (paintSources.TryGetValue(name, out existing))
            {
                ((ImageBrush)existing).ImageSource = wash.ImageSource;
                return;
            }
            paintSources.Add(name, wash);
            var current = new ImageBrush(wash.ImageSource);
            BindingOperations.SetBinding(current, ImageBrush.ImageSourceProperty, new Binding("ImageSource") { Source = wash });
            Application.Current.Resources[name] = current;
        }

        // Stochastic rounding shares one threshold across RGB to keep neutral ramps neutral.
        private static ImageBrush Wash(Color first, Color last, int width, int height, Color? middle = null)
        {
            var pixels = new byte[width * height * 4];
            uint seed = 89431;
            int offset = 0;
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                double t = .84 * x / (width - 1) + .16 * y / (height - 1);
                Color a = first, b = last;
                if (middle.HasValue)
                {
                    if (t < .43) { b = middle.Value; t /= .43; }
                    else { a = middle.Value; t = (t - .43) / .57; }
                }
                t = t * t * (3 - 2 * t);
                seed = unchecked(seed * 1664525u + 1013904223u);
                double jitter = (seed >> 8) / 16777216.0;
                pixels[offset++] = (byte)(a.B + (b.B - a.B) * t + jitter);
                pixels[offset++] = (byte)(a.G + (b.G - a.G) * t + jitter);
                pixels[offset++] = (byte)(a.R + (b.R - a.R) * t + jitter);
                pixels[offset++] = 255;
            }
            var image = BitmapSource.Create(width,height,96,96,PixelFormats.Bgra32,null,pixels,width*4);
            image.Freeze();
            return new ImageBrush(image) { Stretch = Stretch.Fill };
        }

        private sealed class ColorGroup
        {
            public double Weight, Red, Green, Blue;
            public void Add(int r,int g,int b,double weight)
            {
                Red += r * weight;
                Green += g * weight;
                Blue += b * weight;
                Weight += weight;
            }
            public Color Average()
            {
                return Color.FromRgb((byte)(Red / Weight), (byte)(Green / Weight), (byte)(Blue / Weight));
            }
        }

        internal static Color? ArtworkColor(BitmapSource image)
        {
            var bitmap = new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0);
            int w = bitmap.PixelWidth, h = bitmap.PixelHeight;
            var pixels = new byte[w*h*4];
            bitmap.CopyPixels(pixels,w*4,0);
            var groups = new ColorGroup[13];
            for (int i=0; i<groups.Length; i++) groups[i]=new ColorGroup();
            for (int y=0; y<h; y+=Math.Max(1,h/40))
            for (int x=0; x<w; x+=Math.Max(1,w/40))
            {
                int i=(y*w+x)*4;
                int b=pixels[i], g=pixels[i+1], r=pixels[i+2];
                int range=Math.Max(r,Math.Max(g,b))-Math.Min(r,Math.Min(g,b));
                double hue=System.Drawing.Color.FromArgb(r,g,b).GetHue();
                int bin=range<22 ? 12 : (int)((hue+15)/30)%12;
                groups[bin].Add(r,g,b,pixels[i+3]*(.10+range/48.0));
            }
            var best = groups[0];
            foreach (var group in groups) if (group.Weight > best.Weight) best=group;
            if (best.Weight == 0) return null;
            return best.Average();
        }

        private static Brush AlbumBackground(Color? color)
        {
            if (!color.HasValue) return Ui.Brush("Player");
            Color tone = color.Value;
            double strength = Math.Min(.60,56.0 / Math.Max(1,(int)Math.Max(tone.R,Math.Max(tone.G,tone.B))));
            return Wash(Shade(tone,15,strength),Shade(tone,16,strength*.16),544,144);
        }
    }
}
