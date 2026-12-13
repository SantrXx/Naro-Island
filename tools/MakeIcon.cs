using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Collections.Generic;

// Original Naro mark in 128 design units. The small variant omits the mouth
// and eye highlights so that the gaze remains legible in the notification area.
class MakeIcon
{
    static byte[] Draw(int edge)
    {
        int size=edge*6;
        using(var large=new Bitmap(size,size,PixelFormat.Format32bppPArgb))
        using(var canvas=Graphics.FromImage(large))
        using(var tile=new GraphicsPath())
        using(var cat=new GraphicsPath())
        using(var ink=new SolidBrush(Color.FromArgb(11,10,18)))
        using(var lavender=new LinearGradientBrush(new Point(38,0),new Point(90,128),Color.FromArgb(219,211,255),Color.FromArgb(159,141,249)))
        {
            canvas.SmoothingMode=SmoothingMode.AntiAlias;
            canvas.ScaleTransform(size/128f,size/128f);
            tile.AddArc(2,2,64,64,180,90);tile.AddArc(62,2,64,64,270,90);
            tile.AddArc(62,62,64,64,0,90);tile.AddArc(2,62,64,64,90,90);
            tile.CloseFigure();
            canvas.FillPath(lavender,tile);
            cat.AddBezier(16,73,16,56,19,32,22,22);
            cat.AddBezier(22,22,24,16,28,17,33,21);
            cat.AddLine(33,21,48,34);
            cat.AddBezier(48,34,58,32,70,32,80,34);
            cat.AddLine(80,34,95,21);
            cat.AddBezier(95,21,100,17,104,16,106,22);
            cat.AddBezier(106,22,109,32,112,56,112,73);
            cat.AddBezier(112,73,112,96,92,107,64,107);
            cat.AddBezier(64,107,36,107,16,96,16,73);
            cat.CloseFigure();
            canvas.FillPath(ink,cat);
            bool tiny=edge<=24;
            foreach(int x in new[]{44,84}){
                int y=tiny?69:65;
                int w=tiny?28:25;
                canvas.FillEllipse(Brushes.White,x-w/2f,y-w/2f,w,w);
                canvas.FillEllipse(ink,x-5,y-9,13,18);
                if(edge>=48)canvas.FillEllipse(Brushes.White,x+1,y-7,4,4);
            }
            if(!tiny){
                using(var pen=new Pen(Color.White,3.2f)){
                    pen.StartCap=pen.EndCap=LineCap.Round;
                    canvas.DrawBezier(pen,56,84,58,87,63,86,64,81);
                    canvas.DrawBezier(pen,72,84,70,87,65,86,64,81);
                    canvas.FillPolygon(Brushes.White,new Point[]{new Point(59,76),new Point(69,76),new Point(64,82)});
                }
            }
            using(var output=new Bitmap(edge,edge,PixelFormat.Format32bppArgb))
            using(var g=Graphics.FromImage(output))
            using(var bytes=new MemoryStream()){
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                g.DrawImage(large,0,0,edge,edge);
                output.Save(bytes,ImageFormat.Png);
                return bytes.ToArray();
            }
        }
    }

    static void Main(){
        int[] sizes={16,20,24,32,40,48,64,96,128,256};
        var frames=new List<byte[]>();
        using(var w=new BinaryWriter(File.Create("src/Naro.ico"))){
            w.Write((ushort)0);w.Write((ushort)1);w.Write((ushort)sizes.Length);
            int offset=6+16*sizes.Length;
            foreach(int size in sizes){
                byte[] png=Draw(size);
                frames.Add(png);
                w.Write((byte)(size%256));w.Write((byte)(size%256));w.Write((ushort)0);
                w.Write((ushort)1);w.Write((ushort)32);w.Write(png.Length);w.Write(offset);
                offset+=png.Length;
                if(size==256 || size==16)File.WriteAllBytes("build/Naro-"+size+".png",png);
            }
            foreach(var png in frames)w.Write(png);
        }
    }
}
