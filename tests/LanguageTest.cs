using System;
using System.Globalization;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;
using CodexTokenMeter;

class LanguageTest {
    static int count,errors;
    static void Check(bool valid,string label){
        count++;if(!valid){errors++;if(errors<=12)Console.WriteLine("FAIL "+label);}
    }
    // Generate fresh samples with different font sizes, foreground colors,
    // weights and text rendering modes. No capture or live window is required.
    static void Labels(){
        var locator=new Locator();
        foreach(string word in new[]{"Full access","Full Access","Full screen","Ask for approval","Hello world","New account",
            "Full storage","Build failed","Some access","Add context","Full version"}){
            bool target=word=="Full access"||word=="Full Access";
            foreach(bool dark in new[]{false,true})
            foreach(string name in new[]{"Segoe UI","Segoe UI Semibold","Arial","Segoe UI Variable Text"})
            foreach(float sz in new[]{11f,12f,13f,14f,16.25f,19.5f,22.75f,26f,32.5f})
            foreach(var hint in new[]{TextRenderingHint.AntiAlias,TextRenderingHint.AntiAliasGridFit,TextRenderingHint.ClearTypeGridFit}){
                float s=sz/19.25f,x=22*s,y=46;
                using(var b=new Bitmap(715,96,PixelFormat.Format32bppArgb))
                using(var g=Graphics.FromImage(b))
                using(var font=new Font(name,sz,FontStyle.Regular,GraphicsUnit.Pixel))
                using(var plus=new Pen(dark?Color.White:Color.Black,Math.Max(1,2.2f*s))){
                    Drawing.Setup(g);
                    g.Clear(dark?Color.FromArgb(55,54,52):Color.FromArgb(252,252,252));
                    g.TextRenderingHint=hint;
                    g.DrawLine(plus,x-9*s,y,x+9*s,y);g.DrawLine(plus,x,y-9*s,x,y+9*s);
                    Drawing.Write(g,word,font,dark?Color.FromArgb(228,90,16):Color.FromArgb(175,68,0),x+33.5f*s,y);
                    var hit=locator.Find(new PixelBand(b,Point.Empty),Rectangle.Empty);
                    Check(target?(hit!=null&&hit.English):hit==null,word+" "+name+" "+sz+" "+hint+" dark="+dark);
                }
            }
        }
    }
    static void Preferences(){
        var fallback=new CultureInfo("en-US");
        var chinese=new CultureInfo("zh-CN");
        var en=new Anchor{English=true};
        var zh=new Anchor{English=false};
        string dir=Path.Combine(Path.GetTempPath(),"meter-lang-"+Guid.NewGuid().ToString("N"));
        string file=Path.Combine(dir,"language.txt");
        try{
            var prefs=new LanguageSettings(file,chinese);
            Check(prefs.Text==UiText.Chinese&&prefs.Mode==LanguageMode.Auto,"system language until label seen");
            Check(prefs.Observe(en)&&prefs.Text==UiText.English,"follow English");
            Check(!prefs.Observe(null)&&prefs.Text==UiText.English,"no flicker when leaving the window");
            Check(prefs.Observe(zh)&&prefs.Text==UiText.Chinese,"follow Chinese");
            Check(!File.Exists(file),"automatic detection saves no label history");
            Check(prefs.Choose(LanguageMode.English)&&prefs.Text==UiText.English,"switch while active");
            Check(new LanguageSettings(file,chinese).Text==UiText.English,"English override saved");
            Check(!prefs.Observe(en)&&!prefs.Observe(zh)&&prefs.Text==UiText.English,"manual language unchanged by host");
            Check(prefs.Choose(LanguageMode.Auto)&&prefs.Text==UiText.Chinese,"immediately restore latest label");
            Check(prefs.Choose(LanguageMode.Chinese)&&new LanguageSettings(file,fallback).Text==UiText.Chinese,"Chinese override saved");
            File.WriteAllText(file,"unsupported");
            Check(new LanguageSettings(file,fallback).Text==UiText.English,"unknown setting defaults to automatic");
            var local=new Usage{Local=true,Running=true,Total=3000};
            foreach(UiText t in new[]{UiText.English,UiText.Chinese}){
                Check(t.State(local)==t.Running&&t.State(new Usage())==t.Waiting,"localized statuses");
                Check(t.Tooltip(local,DateTime.UtcNow).Contains(t.Recent),"localized tray");
                Check(t.Names("  75%")[2].Contains("75%")&&t.Names("").Length==7,"localized details");
                using(var d=new Details(local,true,t)){
                    var other=UiText.For(!t.IsEnglish);d.SetLanguage(other);
                    Check(d.Text==other.WindowTitle,"open details window language");
                }
            }
            using(var menu=new ContextMenuStrip()){
                var billing=new BillingSettings(dir,"CNY",null);
                int changes=0,manual=0;
                var priceMenu=new BillingMenu(menu,billing,new PriceSync(null),()=>changes++,()=>manual++);
                priceMenu.Fill(UiText.Chinese,local);
                var currencies=(ToolStripMenuItem)menu.Items[0];var prices=(ToolStripMenuItem)menu.Items[1];
                Check(currencies.Text.Contains("CNY")&&prices.Text.Contains("API"),"Chinese currency menu");
                priceMenu.Fill(UiText.English,local);
                Check(currencies.Text.Contains("USD")&&prices.Text.Contains("costs"),"English currency menu");
                currencies.DropDownItems[3].PerformClick();
                Check(billing.PreferredCurrency=="CNY"&&changes==1,"currency action");
                prices.DropDownItems[0].PerformClick();
                Check(!billing.Show&&changes==2,"hide costs");
                var tiers=(ToolStripMenuItem)prices.DropDownItems[2];
                tiers.DropDownItems[2].PerformClick();
                Check(billing.FallbackTier=="fast"&&changes==3,"tier action");
                prices.DropDownItems[prices.DropDownItems.Count-1].PerformClick();
                Check(manual==1,"manual refresh");
            }
        }finally{
            if(File.Exists(file))File.Delete(file);
            if(Directory.Exists(dir)&&Directory.GetFileSystemEntries(dir).Length==0)Directory.Delete(dir);
        }
    }
    [STAThread] static int Main(){
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        Preferences();Labels();
        Console.WriteLine("Language and label tests: "+(count-errors)+"/"+count);
        return errors==0?0:1;
    }
}
