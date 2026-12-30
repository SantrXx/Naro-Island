using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Naro
{
    // All icons share a 24-unit viewbox. Only the frozen outlines are shared across pages.
    internal static class Symbols
    {
        private static readonly Dictionary<string, Geometry> shapes = new Dictionary<string, Geometry> {
            { "shot", Geometry.Parse("M3 7 H6 L8 4 H16 L18 7 H21 Q22 7 22 9 V18 Q22 20 20 20 H4 Q2 20 2 18 V9 Q2 7 3 7 Z M16 13 A4 4 0 1 1 8 13 A4 4 0 1 1 16 13") },
            { "video", Geometry.Parse("M5 5 H14 Q17 5 17 8 V16 Q17 19 14 19 H5 Q2 19 2 16 V8 Q2 5 5 5 Z M17 10 L22 7 V17 L17 14") },
            { "ocr", Geometry.Parse("M3 5 V3 H8 M16 3 H21 V8 M21 16 V21 H16 M8 21 H3 V16 M7 8 H17 M12 8 V17 M10 17 H14") },
            { "voice", Geometry.Parse("M8 6 A4 4 0 0 1 16 6 V11 A4 4 0 0 1 8 11 Z M5 10 V11 A7 7 0 0 0 19 11 V10 M12 18 V22 M9 22 H15") },
            { "clipboard", Geometry.Parse("M8 5 H5 V22 H19 V5 H16 M8 3 H16 V7 H8 Z M9 12 H15 M9 16 H13") },
            { "notes", Geometry.Parse("M4 16 L17 3 Q18 2 19 3 L21 5 Q22 6 21 7 L8 20 L3 21 Z M14 6 L18 10") },
            { "qr", Geometry.Parse("M3 3 H10 V10 H3 Z M14 3 H21 V10 H14 Z M3 14 H10 V21 H3 Z M14 14 H17 V17 H21 V21 H19 M14 19 V21") },
            { "time", Geometry.Parse("M22 12 A10 10 0 1 1 2 12 A10 10 0 1 1 22 12 M12 6 V12 L16 14") },
            { "vpn", Geometry.Parse("M12 2 L21 5 V11 Q21 18 12 22 Q3 18 3 11 V5 Z M8 12 L11 15 L16 9") },
            { "bt", Geometry.Parse("M5 6 L18 17 L12 22 V2 L18 7 L5 18") },
            { "home", Geometry.Parse("M3 10 L12 2 L21 10 V20 Q21 21 20 21 H15 V14 H9 V21 H4 Q3 21 3 20 Z") },
            { "work", Geometry.Parse("M4 5 Q4 3 6 3 H18 Q20 3 20 5 V19 Q20 21 18 21 H6 Q4 21 4 19 Z M8 3 V21 M12 8 H16 M12 12 H15") },
            { "system", Geometry.Parse("M5 4 H19 Q21 4 21 6 V15 Q21 17 19 17 H5 Q3 17 3 15 V6 Q3 4 5 4 Z M12 17 V21 M8 21 H16") },
            { "shelf", Geometry.Parse("M2 14 L6 5 H18 L22 14 V19 Q22 20 21 20 H3 Q2 20 2 19 Z M2 14 H8 L10 17 H14 L16 14 H22") },
            { "bell", Geometry.Parse("M4 17 Q6 14 6 10 V9 A6 6 0 0 1 18 9 V10 Q18 14 20 17 Z M10 20 Q12 23 14 20") },
            { "cloud", Geometry.Parse("M7 17 A5 5 0 0 1 6 7 A7 7 0 0 1 19 9 A4 4 0 0 1 18 17 Z") },
            { "sun", Geometry.Parse("M17 12 A5 5 0 1 1 7 12 A5 5 0 1 1 17 12 M12 2 V4 M12 20 V22 M2 12 H4 M20 12 H22 M5 5 L6.5 6.5 M17.5 17.5 L19 19 M5 19 L6.5 17.5 M17.5 6.5 L19 5") },
            { "snow", Geometry.Parse("M12 2 V22 M3.34 7 L20.66 17 M3.34 17 L20.66 7 M9 4 L12 7 L15 4 M9 20 L12 17 L15 20 M3.5 10.5 L7.7 9.5 L6.6 5.4 M20.5 13.5 L16.3 14.5 L17.4 18.6 M6.6 18.6 L7.7 14.5 L3.5 13.5 M17.4 5.4 L16.3 9.5 L20.5 10.5") },
            { "rain", Geometry.Parse("M7 15 A4.5 4.5 0 0 1 6 6 A7 7 0 0 1 19 7 A4 4 0 0 1 18 15 Z M8 18 L7 21 M13 18 L12 21 M18 18 L17 21") },
            { "storm", Geometry.Parse("M7 16 A5 5 0 0 1 6 6 A7 7 0 0 1 19 8 A4 4 0 0 1 18 16 M13 11 L10 16 H14 L11 22") },
            { "fog", Geometry.Parse("M4 5 H20 M2 10 H14 M18 10 H22 M5 15 H20 M9 20 H17") },
        };

        static Symbols()
        {
            foreach (var shape in shapes.Values) shape.Freeze();
        }

        public static Viewbox Icon(string key, string color="Ink", double size=20)
        {
            var symbol = new Path {
                Data=shapes[key], StrokeThickness=1.8, StrokeLineJoin=PenLineJoin.Round,
                StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round
            };
            symbol.SetResourceReference(Shape.StrokeProperty,color);
            return new Viewbox { Width=size, Height=size, Child=new Canvas { Width=24, Height=24, Children={symbol} } };
        }
    }
}
