using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Globalization;
using System.Runtime.InteropServices;

namespace CodexTokenMeter {
    // A passive hover target. No input hooks and no focus transfer are needed.
    internal sealed class HoverDelay {
        long entered=-1,lastInside=-1;
        internal void Reset(){entered=lastInside=-1;}
        internal bool WantsCard(Rectangle area,Point pointer,long ms,bool displayed){
            if(!Rectangle.Inflate(area,4,2).Contains(pointer)){
                if(lastInside<0 || ms-lastInside>115){Reset();return false;}
                return displayed;
            }
            lastInside=ms;
            if(entered<0)entered=ms;
            return ms-entered>=145;
        }
    }
    internal sealed class Details : Form {
        Usage u;readonly bool dark;
        float scale;
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point pt,uint flags);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor,int type,out uint x,out uint y);
        internal Details(Usage data,bool night){
            u=data;dark=night;scale=1;
            AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;ShowInTaskbar=false;TopMost=true;
            DoubleBuffered=true;KeyPreview=true;
            BackColor=dark?Color.FromArgb(37,38,39):Color.FromArgb(251,251,250);
            Text="Codex · 用量明细";
            Deactivate+=delegate{Close();};
            KeyDown+=delegate(object s,KeyEventArgs e){if(e.KeyCode==Keys.Escape)Close();};
            MouseClick+=delegate(object s,MouseEventArgs e){if(e.X>Width-51*scale && e.Y<51*scale)Close();};
        }
        internal void RefreshData(Usage v){u=v;Invalidate();}
        internal void ShowNearTray(){
            Point at=Cursor.Position;Rectangle area=Screen.FromPoint(at).WorkingArea;
            uint dx,dy;
            try{if(GetDpiForMonitor(MonitorFromPoint(at,2),0,out dx,out dy)==0)scale=Math.Max(0.8f,dx/96f);}catch{}
            scale=Math.Min(scale,Math.Min((area.Height-20)/351f,(area.Width-20)/352f));
            Size=new Size((int)Math.Round(352*scale),(int)Math.Round(351*scale));
            Location=new Point(Math.Max(area.Left+8,Math.Min(area.Right-Width-8,at.X-Width/2)),Math.Max(area.Top+8,Math.Min(area.Bottom-Height-8,at.Y-Height-10)));
            using(GraphicsPath p=Drawing.Rounded(new RectangleF(0,0,Width,Height),14*scale))Region=new Region(p);
            Show();Activate();
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e); Draw(e.Graphics,scale,u,dark);
        }
        internal static void Draw(Graphics g,float s,Usage m,bool dark,bool hover=false){
            Drawing.Setup(g);
            Color paper=dark?Color.FromArgb(37,38,39):Color.FromArgb(251,251,250);
            if(hover){
                using(var bg=new SolidBrush(paper))using(var p=Drawing.Rounded(new RectangleF(0,0,352*s,351*s),14*s))g.FillPath(bg,p);
            }else g.Clear(paper);
            Color ink=Drawing.Ink(dark,false),muted=Drawing.Ink(dark,true),accent=Drawing.Green(dark);
            Color line=dark?Color.FromArgb(65,66,68):Color.FromArgb(223,223,221);
            Color box=dark?Color.FromArgb(46,48,49):Color.FromArgb(239,241,240);
            using(var title=new Font("Microsoft YaHei UI",14*s,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var normal=new Font("Microsoft YaHei UI",12.5f*s,FontStyle.Regular,GraphicsUnit.Pixel))
            using(var small=new Font("Microsoft YaHei UI",11.2f*s,FontStyle.Regular,GraphicsUnit.Pixel))
            using(var number=new Font("Segoe UI Semibold",22*s,FontStyle.Regular,GraphicsUnit.Pixel))
            using(var value=new Font("Segoe UI Semibold",13.5f*s,FontStyle.Regular,GraphicsUnit.Pixel))
            using(var pen=new Pen(line,s))
            using(var border=Drawing.Rounded(new RectangleF(.6f*s,.6f*s,350.8f*s,349.8f*s),14*s)){
                g.DrawPath(pen,border);
                Drawing.Wave(g,accent,20*s,25*s,19*s,1.9f*s);
                Drawing.Write(g,"Codex 用量",title,ink,49*s,25*s);
                string state=!m.Local?"等待本地会话":m.Running?"生成中":"空闲";
                Color stateColor=m.Local && m.Running?accent:muted;
                float x=(hover?330:297)*s-Drawing.Width(g,state,small);
                using(var brush=new SolidBrush(stateColor))g.FillEllipse(brush,x-12*s,22.5f*s,5*s,5*s);
                Drawing.Write(g,state,small,stateColor,x,25*s);
                if(!hover)using(Pen cross=new Pen(muted,1.25f*s)){
                    g.DrawLine(cross,319*s,21*s,327*s,29*s);g.DrawLine(cross,319*s,29*s,327*s,21*s);
                }
                using(GraphicsPath p=Drawing.Rounded(new RectangleF(16*s,48*s,320*s,75*s),10*s))
                using(var b=new SolidBrush(box))g.FillPath(b,p);
                g.DrawLine(pen,174*s,62*s,174*s,109*s);
                Drawing.Write(g,"当前输出速度",small,muted,30*s,68*s);
                Drawing.Write(g,"会话平均速度",small,muted,193*s,68*s);
                string[] rates={Texts.Rate(m.Speed(DateTime.UtcNow),false),Texts.Rate(m.Average,false)};
                for(int i=0;i<2;i++){
                     float xx=(i==0?29:192)*s;
                     Drawing.Write(g,rates[i],number,i==0?stateColor:ink,xx,96*s);
                     Drawing.Write(g,"t/s",normal,muted,xx+Drawing.Width(g,rates[i],number)+6*s,99*s);
                }
                string pct=m.Input>0?"  "+(100.0*m.Cache/m.Input).ToString("0.#",CultureInfo.InvariantCulture)+"%":"";
                string[] names={"会话累计  tokens","输入","其中缓存命中"+pct,"输出","其中推理","本轮累计","最近调用 / 上下文上限"};
                string[] values={
                    m.Local?Texts.Number(m.Total):"—",
                    m.Breakdown?Texts.Number(m.Input):"—",
                    m.Breakdown?Texts.Number(m.Cache):"—",
                    m.Breakdown?Texts.Number(m.Output):"—",
                    m.Breakdown?Texts.Number(m.Reasoning):"—",
                    m.HasTurn?Texts.Number(m.TurnTotal):"—",
                    m.ContextText};
                float[] ys={145,168,188,211,231,259,281};
                for(int i=0;i<names.Length;i++){
                    bool sub=i==2||i==4;Font f=sub?small:normal;Color c=sub?muted:ink;
                    if(sub)g.DrawLine(pen,23*s,(ys[i]-5)*s,23*s,(ys[i]+5)*s);
                    Drawing.Write(g,names[i],f,c,(sub?34:21)*s,ys[i]*s);
                    Drawing.Write(g,values[i],value,i==0?accent:c,330*s-Drawing.Width(g,values[i],value),ys[i]*s);
                }
                g.DrawLine(pen,21*s,244*s,331*s,244*s);
                g.DrawLine(pen,21*s,301*s,331*s,301*s);
                string stamp=m.LastAt==DateTime.MinValue?"等待更新":m.LastAt.ToLocalTime().ToString("HH:mm:ss",CultureInfo.InvariantCulture)+" 更新";
                Drawing.Write(g,m.Local?"均速按各次生成用时加权":"打开本地 Codex 会话后显示",small,muted,21*s,324*s);
                Drawing.Write(g,stamp,small,muted,330*s-Drawing.Width(g,stamp,small),324*s);
            }
        }
        internal static PaintResult Floating(Rectangle row,Rectangle bounds,float dpi,Usage data,bool night){
            float s=Math.Min(Math.Max(0.85f,dpi*.95f),Math.Min((bounds.Width-16)/352f,(bounds.Height-24)/351f));
            float maxSide=Math.Max(row.Top-bounds.Top,bounds.Bottom-row.Bottom);
            s=Math.Min(s,(maxSide-18)/351f);
            if(s<.58f)return null;
            int w=(int)Math.Ceiling(352*s),h=(int)Math.Ceiling(351*s);
            int x=Math.Max(bounds.Left+6,Math.Min(bounds.Right-w-6,row.Left+(row.Width-w)/2));
            // Leave the composing line and the usual IME strip visible when room permits.
            int y=Math.Max(bounds.Top+6,row.Top-h-(int)Math.Round(76*s));
            if(y+h>=row.Top)y=row.Bottom+(int)Math.Round(10*s);
            if(y+h>bounds.Bottom-4)return null;
            Bitmap b=new Bitmap(w,h,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(b)){g.Clear(Color.Transparent);Draw(g,s,data,night,true);}
            return new PaintResult{At=new Point(x,y),Picture=b,Mode="Hover"};
        }
    }
}
