using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Naro
{
    // Frozen brushes and icon outlines are reused when navigating between pages.
    internal static class Surface
    {
        private static readonly Dictionary<string,Geometry> shapes = new Dictionary<string,Geometry>();
        private static Geometry Shape(string d)
        {
            Geometry geometry;
            if (!shapes.TryGetValue(d,out geometry)) {
                geometry=Geometry.Parse(d);
                geometry.Freeze();
                shapes.Add(d,geometry);
            }
            return geometry;
        }

        private static Path Layer(string d, Brush color, double opacity=1, double stroke=0)
        {
            var path=new Path { Data=Shape(d), Opacity=opacity };
            if(stroke==0) path.Fill=color;
            else {
                path.Stroke=color;
                path.StrokeThickness=stroke;
                path.StrokeLineJoin=PenLineJoin.Round;
                path.StrokeStartLineCap=path.StrokeEndLineCap=PenLineCap.Round;
            }
            return path;
        }

        public static Viewbox Glyph(string key,string color,double size)
        {
            var paint=Ui.Brush(color);
            var art=new Canvas { Width=24,Height=24 };
            var p=art.Children;
            switch(key)
            {
                case "watch":
                    p.Add(Layer("M20.5 13 A8.5 8.5 0 1 1 3.5 13 A8.5 8.5 0 1 1 20.5 13 M11 7 H13 V14 H11Z M9 1 H15 V3 H9Z M18 5 L20 3 L22 5 L20 7Z",paint));break;
                case "speed":
                    p.Add(Layer("M3 18 A10 10 0 1 1 21 18 M12 14 L18 9",paint,1,2.4));
                    p.Add(Layer("M14.4 14 A2.4 2.4 0 1 1 9.6 14 A2.4 2.4 0 1 1 14.4 14",paint));break;
                case "network":
                    p.Add(Layer("M2 9 Q12 0 22 9 M5.5 13 Q12 7 18.5 13 M9 17 Q12 14 15 17 M11.8 20 H12.2",paint,1,2.5));break;
                case "color":
                    p.Add(Layer("M12 2 A10 10 0 1 0 12 22 A3 3 0 0 0 15 19 Q13 14 18 14 Q22 14 22 10 Q22 3 12 2 M6 13 A1.6 1.6 0 1 1 6 13.01 M8 8 A1.6 1.6 0 1 1 8 8.01 M14 6 A1.6 1.6 0 1 1 14 6.01 M19 9 A1.6 1.6 0 1 1 19 9.01",paint));break;
                case "chart":
                    p.Add(Layer("M5 19 V13 M12 19 V5 M19 19 V9",paint,1,4));break;
                case "chevron":p.Add(Layer("M9 5 L16 12 L9 19",paint,1,2.6));break;
                case "home":
                    p.Add(Layer("M2 10 L10 3 Q12 1 14 3 L22 10 Q24 12 21 13 L21 19 Q21 22 18 22 H15 V16 Q15 15 14 15 H10 Q9 15 9 16 V22 H6 Q3 22 3 19 V13 Q0 12 2 10",paint));
                    break;
                case "work":
                    p.Add(Layer("M3 5 Q3 2 6 2 H18 Q21 2 21 5 V7 H3Z",paint,.65));
                    p.Add(Layer("M3 8 H21 V19 Q21 22 18 22 H6 Q3 22 3 19 Z M7 11 V13 H17 V11Z M7 16 V18 H14 V16Z",paint));
                    break;
                case "system":
                    p.Add(Layer("M2 6 Q2 3 5 3 H19 Q22 3 22 6 V15 Q22 17 20 17 H4 Q2 17 2 15Z",paint));
                    p.Add(Layer("M9 18 H15 L16 20 H18 V21 H6 V20 H8Z",paint,.75));
                    break;
                case "shot":
                    p.Add(Layer("M2 9 Q2 6 5 6 H7 L9 3 H15 L17 6 H19 Q22 6 22 9 V18 Q22 21 19 21 H5 Q2 21 2 18Z M7 13 A5 5 0 1 0 17 13 A5 5 0 1 0 7 13",paint));
                    p.Add(Layer("M9 13 A3 3 0 1 0 15 13 A3 3 0 1 0 9 13",paint,.64));
                    break;
                case "video":
                    p.Add(Layer("M1 8 Q1 5 4 5 H13 Q16 5 16 8 V16 Q16 19 13 19 H4 Q1 19 1 16Z",paint));
                    p.Add(Layer("M17.5 10 L21 7 Q23 6 23 8 V16 Q23 18 21 17 L17.5 14Z",paint,.79));
                    break;
                case "voice":
                    p.Add(Layer("M8 6 A4 4 0 0 1 16 6 V11 A4 4 0 0 1 8 11Z",paint));
                    p.Add(Layer("M5 10 V11 A7 7 0 0 0 19 11 V10 M12 18 V22",paint,1,2.1));
                    break;
                case "ocr":
                    p.Add(Layer("M2 8 V5 Q2 3 4 3 H8 M16 3 H20 Q22 3 22 5 V8 M2 16 V19 Q2 21 4 21 H8 M16 21 H20 Q22 21 22 19 V16",paint,.72,2));
                    p.Add(Layer("M7 8 H17 M12 8 V17 M10 17 H14",paint,1,2.3));
                    break;
                case "clipboard":
                    p.Add(Layer("M7 4 V6 Q7 8 9 8 H15 Q17 8 17 6 V4 Q21 4 21 7 V19 Q21 22 18 22 H6 Q3 22 3 19 V7 Q3 4 7 4Z M7 11 V13 H17 V11Z M7 16 V18 H14 V16Z",paint));
                    p.Add(Layer("M9 2 H15 V6 H9Z",paint,.72));
                    break;
                case "notes":
                    p.Add(Layer("M3 16 L14 5 L19 10 L8 21 L2 22Z M15.5 3.5 L17 2 Q18 1 20 3 L21 4 Q23 6 22 7 L20.5 8.5Z",paint));
                    break;
                case "qr":
                    p.Add(Layer("M2 2 H11 V11 H2Z M5 5 V8 H8 V5Z M13 2 H22 V11 H13Z M16 5 V8 H19 V5Z M2 13 H11 V22 H2Z M5 16 V19 H8 V16Z M13 13 H16 V16 H13Z M19 13 H22 V19 H19Z M16 16 H19 V22 H13 V19 H16Z M20 20 H22 V22 H20Z",paint));
                    break;
                case "time":
                    p.Add(Layer("M22 12 A10 10 0 1 0 2 12 A10 10 0 1 0 22 12 M11 5 V13 L16 16 L17 14 L13 11.6 V5Z",paint));
                    break;
                case "vpn":
                    p.Add(Layer("M12 1 L21 4 V11 Q21 18 12 23 Q3 18 3 11 V4Z M7 12 L11 16 L18 9 L16.5 7.5 L11 13 L8.5 10.5Z",paint));
                    break;
                case "bt": p.Add(Layer("M5 6 L18 17 L12 22 V2 L18 7 L5 18",paint,1,2.35)); break;
                case "bell":
                    p.Add(Layer("M4 17 Q3 16 5 14 Q6 13 6 9 Q6 4 11 3 Q12 0 13 3 Q18 4 18 9 Q18 13 19 14 Q21 16 20 17 Q12 19 4 17 M9 19 Q12 25 15 19Z",paint));
                    break;
                case "download": p.Add(Layer("M12 3 V15 M6 10 L12 16 L18 10 M3 16 V19 Q3 21 5 21 H19 Q21 21 21 19 V16",paint,1,2.35));break;
                case "power": p.Add(Layer("M14 1 L4 14 H11 L9 23 L21 9 H14Z",paint));break;
                case "keyboard":
                    p.Add(Layer("M2 7 Q2 5 4 5 H20 Q22 5 22 7 V17 Q22 19 20 19 H4 Q2 19 2 17 Z M5 8 V10 H7 V8Z M9 8 V10 H11 V8Z M13 8 V10 H15 V8Z M17 8 V10 H19 V8Z M6 13 V15 H18 V13Z",paint));break;
                case "pinned":
                    p.Add(Layer("M6 3 Q6 2 7 2 H17 Q19 2 18 5 H16 V11 L20 15 V17 H13 L12 23 L11 17 H4 V15 L8 11 V5 H6Z",paint));break;
                case "pin": p.Add(Layer("M14 2 L22 10 M15 4 L8 9 L4 9 L15 20 L15 16 L20 9 M9 15 L3 21",paint,1,2));break;
                case "search":p.Add(Layer("M18 10.5 A7.5 7.5 0 1 0 3 10.5 A7.5 7.5 0 1 0 18 10.5 M16 16 L22 22",paint,1,2.3));break;
                case "settings":
                    p.Add(Layer("M3 7 H6 M12 7 H21 M3 17 H12 M18 17 H21 M12 7 A3 3 0 1 0 6 7 A3 3 0 1 0 12 7 M18 17 A3 3 0 1 0 12 17 A3 3 0 1 0 18 17",paint,1,2));break;
                case "close":p.Add(Layer("M5 5 L19 19 M19 5 L5 19",paint,1,2.6));break;
                case "next":p.Add(Layer("M3 5 Q3 3 5 4 L16 11 Q18 12 16 13 L5 20 Q3 21 3 19Z M18 4 H21 V20 H18Z",paint));break;
                case "previous":p.Add(Layer("M21 5 Q21 3 19 4 L8 11 Q6 12 8 13 L19 20 Q21 21 21 19Z M3 4 H6 V20 H3Z",paint));break;
                case "music":p.Add(Layer("M8 5 L21 2 V17 A3.8 3.1 0 1 1 18 14 V7 L11 9 V19 A3.8 3.1 0 1 1 8 16Z",paint));break;
                case "volume":p.Add(Layer("M2 9 H6 L12 4 V20 L6 15 H2Z",paint));p.Add(Layer("M15 8 Q19 12 15 16 M18.5 5 Q25 12 18.5 19",paint,1,2));break;
                case "folder":
                    p.Add(Layer("M2 7 Q2 4 5 4 H10 L13 7 H20 Q22 7 22 9 V18 Q22 21 19 21 H5 Q2 21 2 18Z",paint,.52));
                    p.Add(Layer("M2 12 Q2 10 4 10 H20 Q22 10 22 12 V19 Q22 21 20 21 H4 Q2 21 2 19Z",paint));break;
                case "shelf":p.Add(Layer("M2 14 L6 5 H18 L22 14 V19 Q22 20 21 20 H3 Q2 20 2 19 Z M2 14 H8 L10 17 H14 L16 14 H22",paint,1,2));break;
                default: return Symbols.Icon(key,color,size);
            }
            return new Viewbox { Width=size,Height=size,Child=art };
        }

        public static SolidColorBrush Tint(string tone,byte opacity)
        {
            var c=((SolidColorBrush)Ui.Brush(tone)).Color;
            c.A=opacity;
            var brush=new SolidColorBrush(c);brush.Freeze();
            return brush;
        }

        public static Border Lens(string key,double size,string tone)
        {
            var bg=new LinearGradientBrush(Tint(tone,58).Color,Tint(tone,22).Color,78);
            bg.GradientStops.Add(new GradientStop(Tint(tone,32).Color,.56));
            bg.Freeze();
            return new Border { Background=bg, Width=size, Height=size, CornerRadius=new CornerRadius(size*.34),
                BorderBrush=Ui.Brush("Rim"), BorderThickness=new Thickness(1), Child=Glyph(key,tone,size*.59) };
        }
    }
}
