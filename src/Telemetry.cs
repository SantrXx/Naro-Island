using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Diagnostics;
namespace Naro {
    internal static partial class Platform {
        internal static Rectangle TelemetryArea(uint pid){
            try{
                IntPtr hwnd=GetForegroundWindow();uint id;GetWindowThreadProcessId(hwnd,out id);
                if(id!=pid || id==0)return Rectangle.Empty;
                using(var p=Process.GetProcessById((int)pid))
                    if(!p.ProcessName.Equals("cs2",StringComparison.OrdinalIgnoreCase))return Rectangle.Empty;
                Bounds b;
                if(!GetWindowRect(hwnd,out b) || b.Right-b.Left<500)return Rectangle.Empty;
                double scale=(b.Bottom-b.Top)/1080.0;
                return new Rectangle(b.Right-(int)(300*scale),b.Top,(int)(300*scale),(int)(53*scale));
            }catch{return Rectangle.Empty;}
        }
    }
    internal static class GameStats {
        internal static Bitmap Mask(Bitmap frame){
            int w=frame.Width,h=frame.Height;
            var mask=new Bitmap(w,h,PixelFormat.Format24bppRgb);
            var pixels=frame.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
            var output=mask.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format24bppRgb);
            try{
                var row=new byte[w*3];
                for(int y=0;y<h;y++){
                    Marshal.Copy(IntPtr.Add(pixels.Scan0,y*pixels.Stride),row,0,row.Length);
                    for(int i=0;i<row.Length;i+=3){
                        int r=row[i+2],g=row[i+1],b=row[i];
                        bool ink=g>135 && g-r>21 && g-b>18 || r>180 && r-g>70 && r-b>70;
                        row[i]=row[i+1]=row[i+2]=(byte)(ink?0:255);
                    }
                    Marshal.Copy(row,0,IntPtr.Add(output.Scan0,y*output.Stride),row.Length);
                }
            }finally{frame.UnlockBits(pixels);mask.UnlockBits(output);}
            return mask;
        }
        internal static int[] Parse(string text){
            var fps=Regex.Match(text,@"(?<![\d.,])(\d{1,4})\s*(?:[кkкc]/|fps|к.сек)",RegexOptions.IgnoreCase);
            var ping=Regex.Match(text,@"(?:пинг|ping|пин[гr]|пипг)\s*[:.]?\s*(\d{1,4})\b",RegexOptions.IgnoreCase);
            return new[]{fps.Success?int.Parse(fps.Groups[1].Value):-1,ping.Success?int.Parse(ping.Groups[1].Value):-1};
        }
        // Six columns of ink on an eight-pixel pitch in the 1080p telemetry font.
        static readonly string[] glyphs={
            "3f21212121212121213f","0e0b0808080808080808","3f332130381f0301013f",
            "1f3131301e3e3031311f","18181c1612113f1e1010","3f0101013f333130333f",
            "1e3321011f3f2321233e","3f30101818080c040606","3f3131313f3f2131313f","1f3131313f3f3031311f","1e3121213f3f2121213f"};
        static readonly int[][] digits=Array.ConvertAll(glyphs,g=>Array.ConvertAll(new[]{0,2,4,6,8,10,12,14,16,18},i=>Convert.ToInt32(g.Substring(i,2),16)));
        static int Number(Bitmap mask,int x,int y){
            int result=0,place=1;
            for(int n=0;n<4;n++,x-=8){
                int[] rows=new int[10];int ink=0;
                for(int r=0;r<10;r++)for(int c=0;c<6;c++)if(mask.GetPixel(x+c,y+r).R==0){rows[r]|=1<<c;ink++;}
                if(ink<5)break;
                int best=99,num=-1;
                for(int i=0;i<digits.Length;i++){
                    int score=0;
                    for(int r=0;r<10;r++){
                        int bits=digits[i][r]^rows[r];
                        while(bits!=0){bits&=bits-1;score++;}
                    }
                    if(score<best){best=score;num=i==10?8:i;}
                }
                if(best>11)return -1;
                result+=place*num;place*=10;
            }
            return place==1?-1:result;
        }
        internal static int[] Fast(Bitmap mask){
            if(mask.Width!=300 || mask.Height!=53)return new[]{-1,-1};
            return new[]{Number(mask,248,12),Number(mask,285,31)};
        }
        internal static async Task<int[]> Sample(uint pid){
            var rect=Platform.TelemetryArea(pid);
            var missing=new[]{-1,-1};
            if(rect.IsEmpty)return missing;
            using(var frame=Capture.Snapshot(rect,false))
            using(var mask=Mask(frame)){
                var values=Fast(mask);
                if(values[0]<0 || values[1]<0){
                    var parsed=Parse(await Capture.Recognize(mask,""));
                    for(int i=0;i<2;i++)if(values[i]<0)values[i]=parsed[i];
                }
                return Platform.ActivePid()==pid?values:missing;
            }
        }
    }
}
