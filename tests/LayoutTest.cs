using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.IO;
using CodexTokenMeter;
class LayoutTest {
 public static int fails,tests;
 static void Check(bool condition,string part){tests++;if(!condition){Console.WriteLine("FAIL "+part);fails++;}}
 static Usage TestData(PriceBook prices){
  var bill=new Bill();
  for(int i=0;i<5;i++)bill.Apply(new Charge{Model="gpt-6.3-astra",Tier="standard",Valid=true,Input=234472,Cached=175854,Output=6800},prices,"standard");
  bill.StartTurn();
  bill.Apply(new Charge{Model="gpt-6.3-astra",Tier="standard",Valid=true,Input=30500,Cached=22875,Output=880},prices,"standard");
  bill.Apply(new Charge{Model="gpt-6.3-astra",Tier="standard",Valid=true,Input=45780,Cached=34335,Output=1080},prices,"standard");
  return new Usage{
  Id="example", Local=true,Running=true,HasSample=true,HasTurn=true,Breakdown=true,Total=1284600,Input=1248640,
  Output=35960,Cache=936480,Reasoning=8480,TurnTotal=78240,LastContext=46860,MaxContext=828400,
  Bill=bill,LastAt=DateTime.UtcNow,LastRate=62.4,MeasuredOutput=35960,MeasuredSeconds=620
 };}
 static bool NoInkAtOrAbove(PaintResult paint,int lastY){
   var img=new PixelBand(paint.Picture,paint.At);
   for(int y=0;y<img.H&&y+img.Origin.Y<=lastY;y++)for(int x=0;x<img.W;x++)
     if(((uint)img.Data[y*img.W+x]>>24)>12)return false;
   return true;
 }
 static int Main(string[] args) {
   string dir=args[0];var finder=new Locator();var rates=new PriceSync(null);
   var data=TestData(rates.Prices);DateTime now=DateTime.UtcNow;
   long[] samples={0,999,1000,1050,12349,12350,999949,999950,1000000,1284600,165712345,999949999,999950000,1234567890,1000000000000,Int64.MaxValue};
   string[] expected={"0","999","1K","1.1K","12.3K","12.4K","999.9K","1M","1M","1.3M","165.7M","999.9M","1B","1.2B","1T","9.2E"};
   for(int i=0;i<samples.Length;i++)
       Check(Texts.InlineTokens(samples[i])==expected[i],"short token count "+samples[i]);
   Check(Texts.InlineTokens(999500,true)=="1M","narrow rounding promotes the unit");
   Check(Texts.InlineTokens(165712345,true)=="166M","minimal width abbreviation");
   var probe=data.Copy();probe.Total=165712345;probe.TurnTotal=64200;
   var wide=new Anchor{Text=new Rectangle(49,12,75,18),FreeRight=1160,Background=Color.FromArgb(55,54,52)};
   foreach(UiText text in new[]{UiText.Chinese,UiText.English}){
      foreach(bool compact in new[]{false,true})
      foreach(bool turn in new[]{false,true}){
         using(var row=Row.Build(wide,probe,now,compact,turn,text)){
            Check(row!=null&&row.Label.StartsWith(turn?"64.2K / ":"165.7M / ",StringComparison.Ordinal),"both languages and scopes stay abbreviated");
         }
      }
      Check(text.Tooltip(probe,now).Contains("165,712,345"),"tray hover retains exact counter");
   }
   Check(Texts.Number(probe.Total)=="165,712,345"&&Texts.Number(probe.TurnTotal)=="64,200","detail fields keep exact counts");
   probe.HasTurn=false;
   using(var row=Row.Build(wide,probe,now,false,true))Check(row!=null&&row.Label.StartsWith("— / ",StringComparison.Ordinal),"no turn does not borrow the session count");
   var hover=new HoverDelay();Rectangle hoverHit=new Rectangle(500,300,200,24);
   Check(!hover.WantsCard(hoverHit,new Point(540,306),10,false),"dwell before showing");
   Check(!hover.WantsCard(hoverHit,new Point(536,306),114,false),"moving across the meter");
   Check(hover.WantsCard(hoverHit,new Point(536,306),158,false),"hover opens");
   Check(hover.WantsCard(hoverHit,new Point(710,300),190,true),"brief exit");
   Check(!hover.WantsCard(hoverHit,new Point(710,300),290,true),"exit hides popup");
   Check(!hover.WantsCard(hoverHit,new Point(540,303),555,false),"new hover must dwell");
   Check(hover.WantsCard(hoverHit,new Point(540,303),705,false),"second hover");
   hover.Reset();
   Check(!hover.WantsCard(hoverHit,new Point(540,303),850,false),"reset on losing focus");
   foreach(UiText text in new[]{UiText.Chinese,UiText.English})
   foreach(FxRate unit in new[]{null,FxRate.USD,rates.Exchange.Get("CNY")})
   foreach(bool dark in new[]{true,false})foreach(float dpi in new[]{1f,1.25f,1.5f,2f}){
      Rectangle viewport=new Rectangle(-1260,50,1248,744);
      Rectangle meter=new Rectangle(-944,700,230,27);
      using(var tip=Details.Floating(meter,viewport,dpi,data,dark,text,unit,rates.Prices.Date)){
        Check(tip!=null && viewport.Contains(tip.Area) && !tip.Area.IntersectsWith(meter),"popup stays inside client area");
        Check(tip!=null && tip.Picture.GetPixel(0,0).A==0,"rounded corners");
      }
   }
   if(args.Length>1 && File.Exists(args[1])){
      using(Bitmap b=new Bitmap(args[1])){
       Anchor a=finder.Find(new PixelBand(b,Point.Empty),Rectangle.Empty);
       Check(a!=null,"IME anchor detection");
       if(a!=null) {
        Console.WriteLine("IME: "+a.Summary());
        Check(a.Score>0.68,"IME label also matches without depending on the plus");
        Check(a.FreeRight>475,"IME shadow incorrectly counted as a native control");
        Check(!a.English,"Chinese host detected in IME test");
        foreach(UiText text in new[]{UiText.Chinese,UiText.English})
        foreach(FxRate unit in new[]{null,rates.Exchange.Get("CNY"),FxRate.USD})
        using(var row=Row.Build(a,data,now,false,false,text,unit)){
         Check(row!=null && row.At.X>a.Text.Right,"IME drawing");
         if(row!=null){
            Console.WriteLine("IME overlay "+row.Area+" "+row.Mode+" visible ink starts after candidate="+NoInkAtOrAbove(row,94));
            Check(NoInkAtOrAbove(row,94),"overlap with IME candidate");
         }
        }
       }
      }
   }
   foreach(bool en in new[]{false,true})
   using(var image=Locator.ReferenceLabel(en)){
     UiText text=UiText.For(en);
     FxRate money=rates.Exchange.Get(en?"USD":"CNY");
     foreach(float factor in new float[]{.60f,.667f,.75f,.8f,1f,1.15f,1.25f,1.5f,1.75f,2f}){
      foreach(int lines in new int[]{1,3,8,21}){
       int h=(int)(factor*image.Height),w=(int)(factor*image.Width);int y=14+lines*16;
       using(var mock=new Bitmap(w+870,y+h+40,PixelFormat.Format32bppArgb))
       using(var g=Graphics.FromImage(mock)){
        g.Clear(Color.FromArgb(55,54,52));
        for(int i=0;i<lines;i++)g.FillRectangle(Brushes.Silver,12,8+i*16,300-i*5,4);
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        g.DrawImage(image,new Rectangle(0,y,w,h));
        var hit=finder.Find(new PixelBand(mock,new Point(-1200,32)),Rectangle.Empty);
        string tag=text.FullAccess+" scale="+factor+", lines="+lines+", score="+finder.BestScore;
        Check(hit!=null,tag);
        if(hit==null)continue;
        Check(hit.English==en,tag+" label language");
        Check(Math.Abs(hit.Center.Y-32-y-h/2)<=3,tag+" baseline");
        using(var row=Row.Build(hit,data,now,false,false,text,money)){
         Check(row!=null && row.At.X>hit.Text.Right && row.Area.Right<hit.FreeRight,tag+" right placement");
         if(row==null)continue;
         Check(row.Label.StartsWith("1.3M / ",StringComparison.Ordinal),tag+" abbreviated total");
         Check(row.Label.Contains("≈")&&row.Label.Contains(text.AverageShort),tag+" average and fees");
         finder.OwnInk=new PixelBand(row.Picture,row.At);
         g.DrawImageUnscaled(row.Picture,row.At.X+1200,row.At.Y-32);
         var after=finder.Find(new PixelBand(mock,new Point(-1200,32)),row.Area);
         Check(after!=null&&after.FreeRight==hit.FreeRight,tag+" scanning own pixels");
         finder.OwnInk=null;
        }
       }
      }
     }
     using(var mock=new Bitmap(744,848,PixelFormat.Format32bppArgb))
     using(var g=Graphics.FromImage(mock)){
        Drawing.Setup(g);g.Clear(Color.FromArgb(30,30,30));
        using(var path=Drawing.Rounded(new RectangleF(15,709,714,125),28))using(var paper=new SolidBrush(Color.FromArgb(55,54,52)))g.FillPath(paper,path);
        g.DrawImageUnscaled(image,38,770);
        using(var f=new Font(text.Font,17,GraphicsUnit.Pixel))Drawing.Write(g,en?"Message Codex":"输入消息",f,Color.FromArgb(165,164,161),52,739);
        g.FillEllipse(Brushes.White,661,770,40,40);
        using(var pen=new Pen(Color.FromArgb(43,43,43),2.5f)){g.DrawLine(pen,681,781,681,799);g.DrawLines(pen,new Point[]{new Point(673,789),new Point(681,781),new Point(689,789)});}
        var a=finder.Find(new PixelBand(mock,Point.Empty),Rectangle.Empty);
        if(a==null)throw new Exception("sample anchor");
        using(var row=Row.Build(a,data,now,false,false,text,money)) {
         Console.WriteLine("Production layout "+text.FullAccess+"  "+row.Label+" width="+row.Area.Width);
         g.DrawImageUnscaled(row.Picture,row.At);
         using(var floating=Details.Floating(row.Area,new Rectangle(0,0,mock.Width,mock.Height),1.42f,data,true,text,money,rates.Prices.Date)){
            Check(floating!=null && floating.Area.Bottom<row.Area.Top,"popup bounds");
            if(floating!=null)g.DrawImageUnscaled(floating.Picture,floating.At);
         }
        }
        mock.Save(Path.Combine(dir,en?"HoverExample.en.png":"HoverExample.png"),ImageFormat.Png);
     }
   }
   foreach(bool en in new[]{false,true})
   foreach(FxRate unit in new[]{null,rates.Exchange.Get("CNY"),rates.Exchange.Get("IDR")})
   foreach(int gap in new[]{0,32,63,85,113,135,161,205,230,275,317,390,460,590}){
     int labelWidth=en?88:75;
     var a=new Anchor{Text=new Rectangle(49,12,labelWidth,en?15:18),FreeRight=49+labelWidth+gap,English=en,Background=Color.FromArgb(55,54,52)};
     foreach(var n in new long[]{0,66,999,1000,100001,999999,2000000,32000009,9200000099}){
        data.Total=n;
        using(var paint=Row.Build(a,data,now,false,false,UiText.For(en),unit)){
         Check(paint==null || (paint.Area.Left>a.Text.Right && paint.Area.Right<a.FreeRight), "avoid overlap "+gap);
         if(gap>=70)Check(paint!=null,"minimum width "+gap);
        }
     }
   }
   Console.WriteLine("Layout tests: "+(tests-fails)+"/"+tests); return fails==0?0:1;
 }
}
