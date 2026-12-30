using System.Drawing;
using System.Windows.Forms;
using System.Drawing.Drawing2D;
using System;

namespace Naro
{
    internal sealed class TrayRenderer : ToolStripProfessionalRenderer
    {
        static readonly Color Surface=Color.FromArgb(24,24,28);
        private Icon menuIcon;
        internal static ContextMenuStrip Create(Func<Size,Icon> getIcon)
        {
            var renderer=new TrayRenderer();
            var font=new Font("Segoe UI",9.5f);
            var menu=new ContextMenuStrip{Font=font,BackColor=Surface,ForeColor=Color.WhiteSmoke,
                Renderer=renderer,ShowImageMargin=false,ShowCheckMargin=true,Padding=new Padding(5,7,5,7)};
            menu.Disposed+=(s,e)=>{font.Dispose();if(renderer.menuIcon!=null)renderer.menuIcon.Dispose();};
            menu.Opening+=(s,e)=>{
                using(var g=menu.CreateGraphics()){
                    double scale=g.DpiX/96.0;
                    int side=scale>=1.9?40:scale>=1.4?32:scale>=1.15?24:20;
                    int padding=(int)Math.Round(6*scale);
                    foreach(ToolStripItem item in menu.Items)
                        if(item is ToolStripMenuItem)item.Padding=new Padding(3,padding,5,padding);
                    if(renderer.menuIcon!=null)renderer.menuIcon.Dispose();
                    renderer.menuIcon=getIcon(new Size(side,side));
                }
            };
            menu.ItemAdded+=(s,e)=>{
                if(e.Item is ToolStripMenuItem)e.Item.Padding=new Padding(3,6,5,6);
            };
            menu.Opened+=(s,e)=>{
                using(var path=Round(new Rectangle(0,0,menu.Width,menu.Height),14)){
                    var old=menu.Region;
                    menu.Region=new Region(path);
                    if(old!=null)old.Dispose();
                }
            };
            return menu;
        }
        private static GraphicsPath Round(Rectangle r,int radius)
        {
            var path=new GraphicsPath();
            int d=radius*2;
            path.AddArc(r.Left,r.Top,d,d,180,90);
            path.AddArc(r.Right-d,r.Top,d,d,270,90);
            path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);
            path.AddArc(r.Left,r.Bottom-d,d,d,90,90);
            path.CloseFigure();return path;
        }
        static Color Accent {
            get {
                var c=((System.Windows.Media.SolidColorBrush)Ui.Brush("Accent")).Color;
                return Color.FromArgb(c.R,c.G,c.B);
            }
        }
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){e.Graphics.Clear(Surface);}
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e){}
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using(var path=Round(new Rectangle(0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1),14))
            using(var pen=new Pen(Color.FromArgb(60,255,255,255)))e.Graphics.DrawPath(pen,path);
        }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var item=e.Item as ToolStripMenuItem;
            if(item==null)return;
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            if(item.Selected){
                using(var path=Round(new Rectangle(5,0,e.ToolStrip.Width-12,item.Height),9))
                using(var fill=new SolidBrush(Color.FromArgb(43,Accent)))e.Graphics.FillPath(fill,path);
            }
            if(item.Owner.Items.IndexOf(item)==0 && menuIcon!=null){
                int cx=(int)Math.Round(18*e.Graphics.DpiX/96);
                e.Graphics.DrawIconUnstretched(menuIcon,new Rectangle(cx-menuIcon.Width/2,
                    (item.Height-menuIcon.Height)/2,menuIcon.Width,menuIcon.Height));
            }
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y=e.Item.Height/2;
            using(var pen=new Pen(Color.FromArgb(32,255,255,255)))e.Graphics.DrawLine(pen,15,y,e.Item.Width-15,y);
        }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            float scale=e.Graphics.DpiX/96f, y=e.Item.Height/2f;
            using(var pen=new Pen(Accent,2*scale){StartCap=LineCap.Round,EndCap=LineCap.Round})
                e.Graphics.DrawLines(pen,new[]{new PointF(13*scale,y),new PointF(17*scale,y+4*scale),new PointF(24*scale,y-4*scale)});
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            var bounds=e.TextRectangle;
            int right=bounds.Right;
            int left=Math.Max(bounds.Left,(int)Math.Round(36*e.Graphics.DpiX/96));
            e.TextRectangle=new Rectangle(left,0,Math.Max(1,right-left),e.Item.Height);
            e.TextFormat=(e.TextFormat & ~TextFormatFlags.Bottom) | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
            e.TextColor=e.Text!=e.Item.Text?Color.FromArgb(172,172,184):Color.WhiteSmoke;
            if(e.Item.Owner.Items.IndexOf(e.Item)==0){
                using(var font=new Font(e.TextFont,FontStyle.Bold)){
                    e.TextFont=font;
                    base.OnRenderItemText(e);
                }
            }else base.OnRenderItemText(e);
        }
    }
}
