using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CodexTokenMeter {
    // Only geometry and palette are observed. No keyboard, mouse, accessibility or remote debugging controls.
    internal static class HostWindow {
        [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int id);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd, out Rect rect);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd, ref Point pt);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, uint flag);
        static int lastPid; static bool lastIsHost; static long checkedAt;
        static bool Match(int pid) {
            long now=DateTime.UtcNow.Ticks;
            if(pid==lastPid && now-checkedAt<TimeSpan.TicksPerSecond*4) return lastIsHost;
            bool valid=false;
            try {
                using(Process p=Process.GetProcessById(pid)) {
                    valid=DesktopWindows.IsDesktopProcess(p);
                }
            } catch {}
            lastPid=pid; lastIsHost=valid; checkedAt=now; return valid;
        }
        internal static IntPtr MainHost() {
            foreach(string name in new string[]{"ChatGPT","Codex"})foreach(Process proc in Process.GetProcessesByName(name)){
                using(proc)try {
                    if(proc.MainWindowHandle!=IntPtr.Zero && Match(proc.Id)) return proc.MainWindowHandle;
                }catch{}
            }
            return IntPtr.Zero;
        }
        internal static bool HostBounds(IntPtr hwnd,out Rectangle bounds,out float dpi) {
            bounds=Rectangle.Empty; dpi=1;
            if(hwnd==IntPtr.Zero || IsIconic(hwnd)||!IsWindowVisible(hwnd)) return false;
            int id; GetWindowThreadProcessId(hwnd,out id); if(!Match(id))return false;
            Rect r; Point pt=Point.Empty;
            if(!GetClientRect(hwnd,out r)||!ClientToScreen(hwnd,ref pt))return false;
            bounds=new Rectangle(pt.X,pt.Y,r.Right-r.Left,r.Bottom-r.Top);
            try { dpi=Math.Max(0.75f,GetDpiForWindow(hwnd)/96f); } catch {}
            return bounds.Width>=260 && bounds.Height>=160;
        }
        internal static bool TryRead(out IntPtr hwnd, out Rectangle bounds, out float dpi) {
            hwnd=GetForegroundWindow(); return HostBounds(hwnd,out bounds,out dpi);
        }
        internal static bool TopAt(IntPtr hwnd,Point point,IntPtr own) {
            IntPtr hit=WindowFromPoint(point);
            return hit==hwnd || (own!=IntPtr.Zero && hit==own) || GetAncestor(hit,2)==hwnd;
        }
        internal static bool StillOn(IntPtr hwnd,Point point,IntPtr own) {
            if(GetForegroundWindow()!=hwnd)return false;
            return TopAt(hwnd,point,own);
        }
    }

    internal sealed class Anchor {
        internal Rectangle Text;
        internal int FreeRight;
        internal Color Background;
        internal double Score;
        internal bool Plus;
        internal float Scale {get{return Text.Width/77f;}}
        internal Point Center {get{return new Point(Text.Left+Text.Width/2,Text.Top+Text.Height/2);}}
        internal string Summary() {
            return String.Format(System.Globalization.CultureInfo.InvariantCulture,
                "anchor={0}x{1} at {2},{3}  scale={4:F2}  gap={5}  bg={6:X6}  match={7:F2}  plus={8}",
                Text.Width,Text.Height,Text.X,Text.Y,Scale,FreeRight-Text.Right,Background.ToArgb()&0xffffff,Score,Plus);
        }
    }

    internal sealed class PixelBand {
        internal int W,H; internal int[] Data; internal Point Origin;
        internal PixelBand(Bitmap bmp,Point origin) {
            W=bmp.Width; H=bmp.Height; Origin=origin; Data=new int[W*H];
            BitmapData bits=bmp.LockBits(new Rectangle(0,0,W,H),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try {
                if(bits.Stride==W*4) Marshal.Copy(bits.Scan0,Data,0,Data.Length);
                else for(int y=0;y<H;y++)Marshal.Copy(IntPtr.Add(bits.Scan0,bits.Stride*y),Data,y*W,W);
            } finally {bmp.UnlockBits(bits);}
        }
        internal static PixelBand FromHost(Rectangle bounds,float dpi,Anchor prior) {
            // The bottom strip is used in memory and discarded immediately. No OCR, no disk writes.
            Rectangle box=bounds;
            int band=Math.Min(box.Height,Math.Max(110,(int)Math.Ceiling(115*dpi)));
            box.Y=box.Bottom-band; box.Height=band;
            if(prior!=null){
                int pad=Math.Max(18,prior.Text.Height*2);
                Rectangle local=Rectangle.FromLTRB(prior.Text.Left-4*pad,prior.Text.Top-pad,
                    prior.Text.Right+Math.Max(340,prior.Text.Width*6),prior.Text.Bottom+pad);
                local.Intersect(bounds);
                if(local.Width>100 && local.Height>24)box=local;
            }
            box.Intersect(System.Windows.Forms.SystemInformation.VirtualScreen);
            if(box.Width<60||box.Height<16)return null;
            using(Bitmap bmp=new Bitmap(box.Width,box.Height,PixelFormat.Format32bppArgb)){
                using(Graphics g=Graphics.FromImage(bmp))g.CopyFromScreen(box.Location,Point.Empty,box.Size,CopyPixelOperation.SourceCopy);
                return new PixelBand(bmp,box.Location);
            }
        }
        internal int Pixel(int x,int y){return Data[Math.Min(H-1,Math.Max(0,y))*W+Math.Max(0,Math.Min(W-1,x))];}
        internal static int Distance(int c,int q){
            int r=Math.Abs(((c>>16)&255)-((q>>16)&255)),g=Math.Abs(((c>>8)&255)-((q>>8)&255)),b=Math.Abs((c&255)-(q&255));
            return Math.Max(r,Math.Max(g,b));
        }
        internal static bool Orange(int c){
            int r=(c>>16)&255,g=(c>>8)&255,b=c&255;
            return r>134 && r-g>51 && g-b>15 && r-b>93 && g<191;
        }
    }

    internal sealed class Locator {
        const int NW=32, NH=9;
        readonly double[] reference;
        // Ignore our glyphs, while still seeing controls that move into the transparent gaps.
        internal PixelBand OwnInk;
        internal int Candidates,OrangePixels,MaxRow;
        internal double BestScore;
        // Render a synthetic label. No desktop capture or personal screenshot
        // is bundled with the program or required to build the reference.
        internal static Bitmap ReferenceLabel(){
            var image=new Bitmap(177,42,PixelFormat.Format32bppArgb);
            using(var g=Graphics.FromImage(image))
            using(var plus=new Pen(Color.White,2.2f))
            using(var font=new Font("Microsoft YaHei UI",19.25f,FontStyle.Regular,GraphicsUnit.Pixel)){
                Drawing.Setup(g);
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.Clear(Color.FromArgb(55,54,52));
                g.DrawLine(plus,5,20,23,20);
                g.DrawLine(plus,14,11,14,29);
                Drawing.Write(g,"完全访问",font,Color.FromArgb(228,90,16),48.75f,21);
            }
            return image;
        }
        internal Locator() {
            using(Bitmap b=ReferenceLabel()) {
                var p=new PixelBand(b,Point.Empty); Rectangle r=InkBox(p,0,0,p.W,p.H);
                reference=Signature(p,r);
            }
        }
        static Rectangle InkBox(PixelBand f,int x1,int y1,int x2,int y2) {
            int left=x2, right=x1-1, top=y2, bottom=y1-1;
            for(int y=y1;y<y2;y++) for(int x=x1;x<x2;x++) if(PixelBand.Orange(f.Data[y*f.W+x])) {
                if(x<left)left=x;if(x>right)right=x;if(y<top)top=y;if(y>bottom)bottom=y;
            }
            return (right<left||bottom<top)?Rectangle.Empty:Rectangle.FromLTRB(left,top,right+1,bottom+1);
        }
        static double[] Signature(PixelBand p, Rectangle r) {
            var sig=new double[NW*NH];
            for(int yy=0;yy<NH;yy++) for(int xx=0;xx<NW;xx++) {
                int count=0;
                for(int py=0;py<4;py++) for(int px=0;px<4;px++){
                    int x=r.X+(xx*8+px*2+1)*r.Width/(NW*8),y=r.Y+(yy*8+py*2+1)*r.Height/(NH*8);
                    if(PixelBand.Orange(p.Data[y*p.W+x])) count++;
                }
                sig[yy*NW+xx]=count/16.0;
            }
            return sig;
        }
        static double Correlation(double[] a,double[] b) {
            double sx=0,sy=0,sxx=0,syy=0,sxy=0;
            for(int i=0;i<a.Length;i++){sx+=a[i];sy+=b[i];sxx+=a[i]*a[i];syy+=b[i]*b[i];sxy+=a[i]*b[i];}
            double n=a.Length;
            return (sxy-sx*sy/n)/Math.Sqrt(Math.Max(1e-8,(sxx-sx*sx/n)*(syy-sy*sy/n)));
        }
        static bool HasPlus(PixelBand p,Rectangle r) {
            double scale=r.Width/77.0;int cx=r.Left-(int)Math.Round(34*scale),cy=r.Top+r.Height/2;
            int arm=Math.Max(3,(int)(7*scale)),window=Math.Max(4,(int)Math.Round(8*scale));
            if(cx<arm+1)return false;
            for(int y=cy-window/2;y<=cy+window/2;y++) for(int x=cx-window;x<=cx+window;x++) {
                int c=p.Pixel(x,y),bg=p.Pixel(x-arm,y-arm);
                if(PixelBand.Distance(c,bg)<50)continue;
                int hit=0;
                for(int s=-arm;s<=arm;s++) {
                    if(PixelBand.Distance(p.Pixel(x+s,y),bg)>44)hit++;
                    if(PixelBand.Distance(p.Pixel(x,y+s),bg)>44)hit++;
                }
                if(hit>=(2*arm+1)*1.51 && PixelBand.Distance(p.Pixel(x+arm,y+arm),bg)<35
                        && PixelBand.Distance(p.Pixel(x-arm,y+arm),bg)<35 && PixelBand.Distance(p.Pixel(x+arm,y-arm),bg)<35) return true;
            }
            return false;
        }
        static int Background(PixelBand p,Rectangle r) {
            int cy=r.Y+r.Height/2; int[] v=new int[15];
            for(int i=0;i<15;i++)v[i]=p.Pixel(r.Right+1+i%3,cy+(i/3-2)*Math.Max(1,r.Height/5)) & 0xffffff;
            Array.Sort(v);return v[7];
        }
        int FreeUntil(PixelBand f,Rectangle r,int bg,Rectangle ignore) {
            // IME candidate windows and their shadows can extend into the padding
            // around this row. Only the central band of the label is meaningful.
            int start=r.Right+Math.Max(3,r.Height/4),cy=r.Top+r.Height/2,dy=(int)Math.Round(0.35*r.Height);
            int run=0;
            for(int x=start;x<f.W;x++){
                int n=0;
                for(int y=Math.Max(0,cy-dy);y<=Math.Min(f.H-1,cy+dy);y++) {
                    if(!ignore.IsEmpty && ignore.Contains(x+f.Origin.X,y+f.Origin.Y)){
                        if(OwnInk==null || ((uint)OwnInk.Pixel(x+f.Origin.X-ignore.X,y+f.Origin.Y-ignore.Y)>>24)>9)continue;
                    }
                    if(PixelBand.Distance(f.Data[y*f.W+x],bg)>44)n++;
                }
                if(n>=Math.Max(2,r.Height/8)){if(++run>=2)return x-1;}else run=0;
            }
            return f.W;
        }
        internal Anchor Find(PixelBand p,Rectangle ignore) {
            Candidates=OrangePixels=MaxRow=0;BestScore=0;if(p==null)return null;
            int[] rows=new int[p.H];
            int[] a=p.Data;
            for(int y=0;y<p.H;y++){
                int count=0;
                for(int i=y*p.W,stop=i+p.W;i<stop;i++) {
                    int c=a[i]; if(((c>>16)&255)>134 && PixelBand.Orange(c))count++;
                }
                rows[y]=count; OrangePixels+=count; if(count>MaxRow)MaxRow=count;
            }
            Anchor best=null;
            for(int y1=0;y1<p.H;y1++){
                if(rows[y1]<2)continue;
                int y2=y1+1;
                while(y2<p.H&&(rows[y2]>=2 || (y2+1<p.H&&rows[y2+1]>=2)))y2++;
                int h=y2-y1;
                if(h>=6&&h<=74){
                    int gap=Math.Max(3,h/3),first=-1,last=-1;
                    for(int x=0;x<=p.W;x++){
                        bool on=false;
                        if(x<p.W)for(int y=y1;y<y2;y++)if(PixelBand.Orange(a[y*p.W+x])){on=true;break;}
                        if(on) {if(first<0)first=x; last=x;}
                        if(first<0 || (x<p.W && x-last<=gap))continue;
                        if(last-first>=25 && last-first<=300){
                            Rectangle r=InkBox(p,first,Math.Max(0,y1-1),last+1,Math.Min(p.H,y2+1));
                            double aspect=r.Width/(double)r.Height;
                            if(aspect>3.25&&aspect<5.75){
                                Candidates++; bool plus=HasPlus(p,r);
                                double score=Correlation(reference,Signature(p,r));
                                if(score>BestScore)BestScore=score;
                                if(score>0.68 || (plus&&score>0.12) || (plus&&aspect>=3.7&&aspect<=4.92)){
                                    int bg=Background(p,r);int edge=FreeUntil(p,r,bg,ignore);
                                    r.Offset(p.Origin);
                                    if(best==null || score+(plus?0.7:0) >= best.Score+(best.Plus?0.7:0)-0.09) {
                                        best=new Anchor {Text=r,FreeRight=edge+p.Origin.X,Background=Color.FromArgb(255,Color.FromArgb(bg)),Score=score,Plus=plus};
                                    }
                                }
                            }
                        }
                        first=last=-1;
                    }
                }
                y1=y2-1;
            }
            return best;
        }
    }
}
