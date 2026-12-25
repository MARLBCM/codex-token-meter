using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Globalization;
using System.ComponentModel;

namespace CodexTokenMeter {
    internal static class Texts {
        static readonly CultureInfo C=CultureInfo.InvariantCulture;
        static readonly string[] Units={"","K","M","B","T","P","E"};
        internal static string Number(long n){return n.ToString("N0",C);}
        // The inline meter gets at most one decimal. Keep all counters intact
        // so the floating card always shows the exact number.
        internal static string InlineTokens(long value,bool condensed=false) {
            if(value<1000)return value.ToString(C);
            decimal scaled=value;int unit=0;
            while(scaled>=1000m&&unit<Units.Length-1){scaled/=1000m;unit++;}
            int places=condensed&&scaled>=10m?0:1;
            decimal rounded=Math.Round(scaled,places,MidpointRounding.AwayFromZero);
            if(rounded>=1000m&&unit<Units.Length-1){rounded=1m;unit++;}
            return rounded.ToString("0.#",C)+Units[unit];
        }
        internal static string Count(long value,bool shortForm) {
            if(value<1000)return value.ToString(C);
            double n=value;int i=0;
            while(n>=1000 && i<Units.Length-1){n/=1000.0;i++;}
            int places=shortForm?(n<10?1:0):(n<10?2:(n<100?1:0));
            if(Math.Round(n,places,MidpointRounding.AwayFromZero)>=1000 && i<Units.Length-1){n/=1000.0;i++;}
            return n.ToString(places==2?"0.00":places==1?"0.0":"0",C)+Units[i];
        }
        internal static string Rate(double? v,bool compact) {
            if(!v.HasValue)return "—";
            double n=Math.Max(0,v.Value);
            if(n>=1000)return Count((long)Math.Round(n),true);
            return n.ToString(n<0.05||compact||n>=100?"0":"0.0",C);
        }
    }

    internal sealed class PaintResult : IDisposable {
        internal Bitmap Picture;
        internal Point At;
        internal string Mode,Label;
        internal Rectangle Area {get{return new Rectangle(At,Picture.Size);}}
        public void Dispose(){if(Picture!=null)Picture.Dispose();Picture=null;}
    }

    internal static class Drawing {
        internal static Color Ink(bool dark,bool muted) {
            return dark?(muted?Color.FromArgb(193,192,188):Color.FromArgb(242,241,238)):
                (muted?Color.FromArgb(96,97,101):Color.FromArgb(43,44,48));
        }
        internal static Color Green(bool dark){return dark?Color.FromArgb(110,222,190):Color.FromArgb(1,116,92);}
        internal static void Setup(Graphics g){
            g.PageUnit=GraphicsUnit.Pixel;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            g.CompositingQuality=CompositingQuality.HighQuality;
        }
        internal static void Wave(Graphics g,Color c,float x,float cy,float w,float weight) {
            using(Pen pen=new Pen(c,weight)){
                pen.LineJoin=LineJoin.Round;pen.StartCap=pen.EndCap=LineCap.Round;
                g.DrawLines(pen,new PointF[]{new PointF(x,cy),new PointF(x+w*.20f,cy),new PointF(x+w*.36f,cy-w*.36f),
                     new PointF(x+w*.57f,cy+w*.35f),new PointF(x+w*.74f,cy-w*.14f),new PointF(x+w*.83f,cy),new PointF(x+w,cy)});
            }
        }
        internal static GraphicsPath Rounded(RectangleF r,float radius) {
            GraphicsPath p=new GraphicsPath();float d=radius*2;
            p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);
            p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
        }
        internal static Bitmap AppImage(int size) {
            var img=new Bitmap(size,size,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(img)){
                Setup(g);g.Clear(Color.Transparent);
                using(var b=new SolidBrush(Color.FromArgb(15,111,93)))using(var p=Rounded(new RectangleF(0,0,size-1,size-1),size*.26f))g.FillPath(b,p);
                Wave(g,Color.FromArgb(214,255,244),size*.14f,size*.49f,size*.68f,Math.Max(1.3f,size*.075f));
            }return img;
        }
        internal static float Width(Graphics g,string s,Font font) {
            return g.MeasureString(s,font,4096,StringFormat.GenericTypographic).Width;
        }
        internal static void Write(Graphics g,string text, Font font,Color col,float x,float cy) {
            using(var brush=new SolidBrush(col))
            using(var sf=new StringFormat(StringFormat.GenericTypographic)){
                sf.LineAlignment=StringAlignment.Center;sf.FormatFlags|=StringFormatFlags.NoWrap|StringFormatFlags.NoClip;
                g.DrawString(text,font,brush,new PointF((float)Math.Round(x),cy),sf);
            }
        }
    }
    internal static class Row {
        // Size negotiation never extends into a neighbouring native control.
        internal static PaintResult Build(Anchor anchor,Usage u,DateTime now,bool compact,bool thisTurn,UiText text=null,FxRate money=null) {
            if(text==null)text=UiText.For(anchor.English);
            string cost=CostDisplay.Amount(u,money,thisTurn,true);
            long total=thisTurn && u.HasTurn?u.TurnTotal:u.Total;
            double? speed=u.Speed(now);
            float s=Math.Max(0.42f,Math.Min(3.5f,anchor.Scale));
            bool dark=anchor.Background.GetBrightness()<.54f;
            for(int mode=compact?1:0;mode<=4;mode++){
                bool condensed=mode>=2;
                int space=(int)Math.Round((mode<=0?17:mode==1?13:mode==2?10:7)*s);
                int margin=(int)Math.Round((mode<2?11:6)*s);
                int max=anchor.FreeRight-anchor.Text.Right-space-margin;
                string amount=thisTurn && !u.HasTurn?"—":Texts.InlineTokens(total,condensed),rate=Texts.Rate(speed,condensed);
                float fs=Math.Max(9.0f,(mode<=0?18.5f:mode==1?18f:mode==2?16.5f:mode==3?15f:13f)*s);
                int h=Math.Max(16,(int)Math.Ceiling(28*s));
                if(max<28)continue;
                Bitmap bmp=new Bitmap(Math.Min(1500,Math.Max(64,(int)(560*s))),h,PixelFormat.Format32bppPArgb);
                int w;bool hasAverage=false,hasCost=false;
                using(Graphics g=Graphics.FromImage(bmp))
                using(var main=new Font("Segoe UI Semibold",fs,FontStyle.Regular,GraphicsUnit.Pixel))
                using(var sub=new Font("Segoe UI",Math.Max(9.0f,fs*.86f),FontStyle.Regular,GraphicsUnit.Pixel)){
                    Drawing.Setup(g);g.Clear(Color.Transparent);
                    float x=2, cy=h*.5f-.3f*s;
                    Color fg=Drawing.Ink(dark,false),dim=Drawing.Ink(dark,true),accent=speed.HasValue && speed.Value>0?Drawing.Green(dark):dim;
                    if(thisTurn){
                        Drawing.Write(g,"Δ",sub,dim,x,cy);x+=Drawing.Width(g,"Δ",sub)+3*s;
                    }
                    Drawing.Write(g,amount,main,fg,x,cy);x+=Drawing.Width(g,amount,main);
                    if(mode<=0){x+=4*s;Drawing.Write(g,"tokens",sub,dim,x,cy+.6f*s);x+=Drawing.Width(g,"tokens",sub);}
                    if(mode<3) {
                        x+=(mode<=0?13:mode==1?11:8)*s;
                        Drawing.Wave(g,accent,x,cy+0.8f*s,(mode<=0?18:mode==1?16:14)*s,Math.Max(1.15f,1.75f*s));
                        x+=(mode<=0?24:mode==1?22:18)*s;
                    }else{
                        x+=5*s;
                        using(var b=new SolidBrush(dim))g.FillEllipse(b,x,cy-1*s,Math.Max(1.6f,2.3f*s),Math.Max(1.6f,2.3f*s));
                        x+=7*s;
                    }
                    Drawing.Write(g,rate,main,accent,x,cy);x+=Drawing.Width(g,rate,main)+(mode<=1?4:2)*s;
                    string unit=mode<4?"t/s":"/s";
                    Drawing.Write(g,unit,sub,dim,x,cy+.6f*s);x+=Drawing.Width(g,unit,sub);
                    if(mode<=0)using(var caption=new Font(text.Font,Math.Max(9f,fs*(text.IsEnglish ? .86f : .79f)),FontStyle.Regular,GraphicsUnit.Pixel)){
                        string average=Texts.Rate(u.Average,false);
                        float need=33*s+Drawing.Width(g,text.AverageShort,caption)+Drawing.Width(g,average,main)+Drawing.Width(g,"t/s",sub);
                        if(x+need+4<=max){
                            hasAverage=true;x+=12*s;
                            using(Pen pen=new Pen(Color.FromArgb(78,dim),Math.Max(1.0f,s)))g.DrawLine(pen,x,cy-6.5f*s,x,cy+6.5f*s);
                            x+=11*s;Drawing.Write(g,text.AverageShort,caption,dim,x,cy);x+=Drawing.Width(g,text.AverageShort,caption)+6*s;
                            Drawing.Write(g,average,main,fg,x,cy);x+=Drawing.Width(g,average,main)+4*s;
                            Drawing.Write(g,"t/s",sub,dim,x,cy+.6f*s);x+=Drawing.Width(g,"t/s",sub);
                        }
                    }
                    if(mode<=1 && cost!="—"){
                        float needed=22*s+Drawing.Width(g,cost,sub);
                        if(x+needed+4<=max && x+needed+4<=bmp.Width){
                            hasCost=true;x+=11*s;
                            using(Pen pen=new Pen(Color.FromArgb(78,dim),Math.Max(1f,s)))g.DrawLine(pen,x,cy-6.5f*s,x,cy+6.5f*s);
                            x+=11*s;Drawing.Write(g,cost,sub,fg,x,cy+.6f*s);x+=Drawing.Width(g,cost,sub);
                        }
                    }
                    w=(int)Math.Ceiling(x)+2;
                }
                if(w<=max && w<=bmp.Width) {
                    Bitmap cropped=bmp.Clone(new Rectangle(0,0,w,h),PixelFormat.Format32bppPArgb);bmp.Dispose();
                    return new PaintResult{Picture=cropped,At=new Point(anchor.Text.Right+space,anchor.Center.Y-h/2-1),
                        Mode=new string[]{"Standard","Compact","Short","Minimal","Micro"}[mode],Label=amount+" / "+rate+" t/s"+(hasAverage?" "+text.AverageShort+" "+Texts.Rate(u.Average,false):"")+(hasCost?" "+cost:"")};
                }
                bmp.Dispose();
            }
            // If the controls nearly touch, use two short lines within the same toolbar row.
            int gutter=(int)Math.Ceiling(s*6), available=anchor.FreeRight-anchor.Text.Right-2*gutter;
            int height=(int)Math.Ceiling(30*s);
            if(available<28 || height<21)return null;
            string top=(thisTurn?"Δ ":"")+(thisTurn && !u.HasTurn?"—":Texts.InlineTokens(total,true)),bottom=Texts.Rate(speed,true)+"/s";
            using(var canvas=new Bitmap(Math.Min(available,300),height,PixelFormat.Format32bppPArgb))
            using(var g=Graphics.FromImage(canvas))
            using(var f=new Font("Segoe UI Semibold",Math.Max(9.0f,12.2f*s),FontStyle.Regular,GraphicsUnit.Pixel)){
                Drawing.Setup(g);g.Clear(Color.Transparent);
                int width=4+(int)Math.Ceiling(Math.Max(Drawing.Width(g,top,f),Drawing.Width(g,bottom,f)));
                if(width>canvas.Width)return null;
                Drawing.Write(g,top,f,Drawing.Ink(dark,false),2,height*.25f);
                Drawing.Write(g,bottom,f,speed.GetValueOrDefault()>0?Drawing.Green(dark):Drawing.Ink(dark,true),2,height*.75f);
                return new PaintResult{Picture=canvas.Clone(new Rectangle(0,0,width,height),PixelFormat.Format32bppPArgb),
                    At=new Point(anchor.Text.Right+gutter,anchor.Center.Y-height/2),Label=top+" / "+bottom,Mode="Stacked"};
            }
        }
    }

    // This window is never parented to the desktop client. It has no editable area,
    // never becomes active and ignores hit testing, focus, drag and scroll.
    internal sealed class Overlay : NativeWindow,IDisposable {
        const int Layered=0x80000, Transparent=0x20, Tool=0x80, NoActivate=0x08000000;
        const uint NoSize=1,NoMove=2,NoFocus=0x10,Show=0x40,NoOwnerMove=0x200;
        const int Popup=unchecked((int)0x80000000);
        [StructLayout(LayoutKind.Sequential,Pack=1)] struct Blend {public byte Op,Flags,Opacity,Alpha;}
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd,IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("user32.dll",SetLastError=true)] static extern bool UpdateLayeredWindow(IntPtr h,IntPtr dst,ref Point pos,ref Size size,IntPtr src,ref Point from,int key,ref Blend blend,int flags);
        [DllImport("user32.dll",SetLastError=true)] static extern bool SetWindowPos(IntPtr hw,IntPtr insertAfter,int x,int y,int w,int h,uint options);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd,int mode);
        internal Rectangle Bounds=Rectangle.Empty; internal bool Showing;
        internal Overlay() {
            CreateParams cp=new CreateParams();cp.Caption="Codex Token Meter";cp.Style=Popup;cp.ExStyle=Layered|Transparent|Tool|NoActivate;
            cp.Width=1;cp.Height=1;CreateHandle(cp);
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x0084){m.Result=new IntPtr(-1);return;}
            if(m.Msg==0x0021){m.Result=new IntPtr(3);return;}
            if(m.Msg==0x0014){m.Result=new IntPtr(1);return;}
            base.WndProc(ref m);
        }
        internal void Paint(PaintResult paint) {
            Point dest=paint.At,from=Point.Empty;Size size=paint.Picture.Size;
            IntPtr screen=GetDC(IntPtr.Zero),mem=IntPtr.Zero,bitmap=IntPtr.Zero,old=IntPtr.Zero;
            try {
                mem=CreateCompatibleDC(screen);bitmap=paint.Picture.GetHbitmap(Color.FromArgb(0));old=SelectObject(mem,bitmap);
                Blend blend=new Blend{Op=0,Flags=0,Opacity=255,Alpha=1};
                if(!UpdateLayeredWindow(Handle,screen,ref dest,ref size,mem,ref from,0,ref blend,2))throw new Win32Exception();
                if(!Showing) {
                    if(!SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,NoSize|NoMove|NoFocus|Show|NoOwnerMove))throw new Win32Exception();
                }
                Bounds=paint.Area;Showing=true;
            } finally {
                if(old!=IntPtr.Zero)SelectObject(mem,old);
                if(bitmap!=IntPtr.Zero)DeleteObject(bitmap);
                if(mem!=IntPtr.Zero)DeleteDC(mem);
                if(screen!=IntPtr.Zero)ReleaseDC(IntPtr.Zero,screen);
            }
        }
        internal void Hide(){if(Showing)ShowWindow(Handle,0);Showing=false;Bounds=Rectangle.Empty;}
        public void Dispose(){Hide();DestroyHandle();}
    }
}
