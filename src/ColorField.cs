using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;

namespace Naro {
    internal sealed class ColorField:FrameworkElement {
        double hue,sat,value;
        int drag;
        bool sending;
        public Action<string> Picked;
        readonly LinearGradientBrush spectrum=new LinearGradientBrush {StartPoint=new Point(),EndPoint=new Point(1,0)};
        readonly Brush shade=new LinearGradientBrush(Color.FromArgb(0,0,0,0),Colors.Black,90);
        public ColorField(){
            Height=178;Margin=new Thickness(0,6,0,9);Focusable=true;Cursor=Cursors.Cross;
            for(int i=0;i<=6;i++)spectrum.GradientStops.Add(new GradientStop(Hsv(i*60,1,1),i/6.0));
            spectrum.Freeze();
        }
        internal static Color Hsv(double h,double s,double v){
            Func<double,byte> channel=n=>{
                double k=(n+h/60)%6;
                return (byte)Math.Round(255*v*(1-s*Math.Max(0,Math.Min(1,Math.Min(k,4-k)))));
            };
            return Color.FromRgb(channel(5),channel(3),channel(1));
        }
        public void Read(Color c){
            if(sending)return;
            var rgb=System.Drawing.Color.FromArgb(c.R,c.G,c.B);
            double high=Math.Max(c.R,Math.Max(c.G,c.B)),low=Math.Min(c.R,Math.Min(c.G,c.B));
            if(high!=low)hue=rgb.GetHue();
            sat=high==0?0:1-low/high;value=high/255;
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc){
            double width=Math.Max(1,ActualWidth-16);
            dc.DrawRectangle(Brushes.Transparent,null,new Rect(RenderSize));
            dc.DrawRoundedRectangle(new LinearGradientBrush(Colors.White,Hsv(hue,1,1),0),null,new Rect(8,6,width,130),10,10);
            dc.DrawRoundedRectangle(shade,null,new Rect(8,6,width,130),10,10);
            dc.DrawRoundedRectangle(spectrum,null,new Rect(8,154,width,13),6,6);
            foreach(var p in new[]{new Point(8+sat*width,6+(1-value)*130),new Point(8+hue/360*width,160.5)}){
                dc.DrawEllipse(null,new Pen(Brushes.Black,4),p,7,7);
                dc.DrawEllipse(null,new Pen(Brushes.White,2.4),p,7,7);
            }
        }
        void Pick(Point p){
            double x=Math.Max(0,Math.Min(1,(p.X-8)/Math.Max(1,ActualWidth-16)));
            if(drag==1){sat=x;value=1-Math.Max(0,Math.Min(1,(p.Y-6)/130));}
            else hue=x*360;
            var c=Hsv(hue,sat,value);
            sending=true;
            try{Picked(string.Format("#{0:X2}{1:X2}{2:X2}",c.R,c.G,c.B));}finally{sending=false;}
            InvalidateVisual();
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){
            Focus();if(!CaptureMouse())return;
            var p=e.GetPosition(this);drag=p.Y<145?1:2;Pick(p);e.Handled=true;
        }
        protected override void OnMouseMove(MouseEventArgs e){if(IsMouseCaptured)Pick(e.GetPosition(this));}
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){if(IsMouseCaptured)ReleaseMouseCapture();}
    }
}
