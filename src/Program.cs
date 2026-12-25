using System;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Globalization;
using System.Reflection;
using System.IO.MemoryMappedFiles;
using System.Threading;
using System.Text;
using System.Collections.Generic;

[assembly: AssemblyTitle("Codex Token Meter")]
[assembly: AssemblyDescription("Local usage and generation rate for Codex")]
[assembly: AssemblyProduct("Codex Token Meter")]
[assembly: AssemblyCopyright("Copyright (c) 2026 MARLBCM")]
[assembly: AssemblyMetadata("SPDX-License-Identifier","LicenseRef-MITNC-1.0")]
[assembly: AssemblyVersion(CodexTokenMeter.Program.Release+".0")]
[assembly: AssemblyFileVersion(CodexTokenMeter.Program.Release+".0")]
namespace CodexTokenMeter {
    internal static class Program {
        internal const string Release="1.4.0";
#if METER_LIFETIME_TEST
        internal const string Name=@"Local\CodexTokenMeter.IsolatedTest.v1.";
        internal const bool ShowTray=false;
#else
        internal const string Name=@"Local\CodexTokenMeter.Desktop.v1.";
        internal const bool ShowTray=true;
#endif
        [STAThread] static int Main(string[] args) {
            if(args.Length==3&&args[0]=="--apply-update")return UpdateInstaller.Apply(args[1],args[2]);
            string health=args.Length==3&&args[0]=="--updated"?args[1]:null;
            int viewFlags=0;
            if(health!=null&&!UpdateInstaller.Layout(args[2],out viewFlags))return 3;
            if(args.Length==2&&args[0]=="--recovered"&&!UpdateInstaller.Layout(args[1],out viewFlags))return 3;
            if(args.Length==1&&args[0]=="--pair-stdin")return SyncPair.FromPipe();
            bool pair=Array.IndexOf(args,"--launch-codex")>=0;
            bool follow=Array.IndexOf(args,"--follow-codex")>=0;
            bool hook=Array.IndexOf(args,"--codex-session")>=0;
            bool stop=Array.IndexOf(args,"--exit")>=0;
            if(hook)return Integration.OnSession();
            if(pair&&!Integration.Activate())return 2;
            bool first;
            using(var mutex=new Mutex(true,Name+"Instance",out first)) {
                if(!first||stop){
                    try {
                        if(stop||(!pair&&!follow))using(var signal=EventWaitHandle.OpenExisting(Name+(stop?"Close":"Details")))signal.Set();
                        else using(var signal=EventWaitHandle.OpenExisting(Name+"Recheck"))signal.Set();
                    }
                    catch(WaitHandleCannotBeOpenedException){}
                    return 0;
                }
                try {
                    var hosts=new DesktopWindows();
                    if(!Lifetime.AwaitWindow(hosts,pair||follow?Lifetime.StartupLimit:0))return 0;
                    Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
                    using(var context=new Widget(Array.IndexOf(args,"--diagnostics")>=0,hosts,null,null,Array.IndexOf(args,"--no-updates")>=0,viewFlags))
                    using(var ready=new System.Windows.Forms.Timer{Interval=750}){
                        if(health!=null){
                            ready.Tick+=delegate{ready.Stop();UpdateInstaller.SignalHealthy(health);};
                            ready.Start();
                        }
                        Application.Run(context);
                    }
                } finally {mutex.ReleaseMutex();}
            }
            return 0;
        }
    }

    internal static class AppIcon {
        [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr icon);
        internal static Icon Make(int size){
            using(var image=Drawing.AppImage(size)){
                IntPtr handle=image.GetHicon();
                try {using(Icon borrowed=Icon.FromHandle(handle))return (Icon)borrowed.Clone();}
                finally {DestroyIcon(handle);}
            }
        }
    }

    internal sealed class Widget : ApplicationContext {
        readonly NotifyIcon tray;
        readonly Icon icon;
        readonly ContextMenuStrip menu;
        readonly Overlay display=new Overlay();
        readonly Overlay tooltip=new Overlay();
        readonly HoverDelay hoverDelay=new HoverDelay();
        readonly Locator locate=new Locator();
        readonly Source source=new Source(Source.DefaultHome);
        readonly Control ui=new Control();
        readonly RouteWatch routes;
        readonly Dictionary<string,Usage> recent=new Dictionary<string,Usage>();
        readonly LinkedList<string> visited=new LinkedList<string>();
        readonly System.Windows.Forms.Timer pulse=new System.Windows.Forms.Timer();
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly EventWaitHandle exit=new EventWaitHandle(false,EventResetMode.AutoReset,Program.Name+"Close");
        readonly EventWaitHandle details=new EventWaitHandle(false,EventResetMode.AutoReset,Program.Name+"Details");
        readonly EventWaitHandle recheck=new EventWaitHandle(false,EventResetMode.AutoReset,Program.Name+"Recheck");
        readonly Lifetime lifetime;
        readonly object readLock=new object();
        MemoryMappedFile diagnostic;
        MemoryMappedViewAccessor stats;
        volatile Usage data=new Usage{Status="starting"}; volatile bool closing;
        int reading,disposeStarted;
        string selected="";
        long switches,lastSwitchMs;
        readonly LanguageSettings language;
        readonly BillingSettings billing;
        readonly PriceSync prices;
        readonly BillingMenu billingMenu;
        readonly SyncMenu syncMenu;
        readonly UpdateMenu updates;
        FxRate CurrencyRate {get{return billing.Show?prices.Exchange.Get(billing.Unit(language.Text)):null;}}
        readonly ToolStripItem showDetails,showLicense,quit;
        readonly ToolStripMenuItem languages=new ToolStripMenuItem();
        readonly ToolStripMenuItem[] choices=new ToolStripMenuItem[3];
        ToolStripMenuItem compact,turn,pause;
        Details card;
        Form license;
        Rectangle client;
        IntPtr owner;
        Anchor anchor;
        string viewKey="",tipKey="",state="starting",lastGood="",previousStatus="",label="";
        long hints;
        long nextLocate,nextPoll,nextInfo,lastShown,signs,paints,verified,lastMatch,nextRates;
        DateTime configWrite;
        int notFound;
        bool dark=true;
        internal Widget(bool enableDiagnostics,IWindowSource hostWindows,LanguageSettings settings=null,BillingSettings charges=null,bool noUpdates=false,int viewFlags=0) {
            language=settings??LanguageSettings.ForUser();
            billing=charges??BillingSettings.ForUser();
            prices=new PriceSync(charges==null?BillingSettings.Folder:null);
            lifetime=new Lifetime(hostWindows);
            if(enableDiagnostics)try{
                diagnostic=MemoryMappedFile.CreateOrOpen(Program.Name+"Summary",4096,MemoryMappedFileAccess.ReadWrite);
                stats=diagnostic.CreateViewAccessor(0,4096);
            }catch{}
            icon=AppIcon.Make(32);
            menu=new ContextMenuStrip();
            menu.ShowCheckMargin=true;menu.ShowImageMargin=false;
            showDetails=menu.Items.Add("",null,delegate{OpenDetails();});
            menu.Items.Add(new ToolStripSeparator());
            compact=Option();
            turn=Option();
            pause=Option();
            compact.Checked=(viewFlags&1)!=0;
            turn.Checked=(viewFlags&2)!=0;
            pause.Checked=(viewFlags&4)!=0;
            menu.Items.Add(languages);
            AddLanguage(LanguageMode.Auto,"");
            AddLanguage(LanguageMode.Chinese,"简体中文");
            AddLanguage(LanguageMode.English,"English");
            billingMenu=new BillingMenu(menu,billing,prices,BillingChanged,delegate{UpdatePrices(true);});
            if(charges==null)syncMenu=new SyncMenu(menu,prices,billing);
            tray=new NotifyIcon{Icon=icon,Text="Codex Token Meter",ContextMenuStrip=menu,Visible=Program.ShowTray};
            if(charges==null)updates=new UpdateMenu(menu,tray,()=>language.Text,noUpdates);
            menu.Opening+=delegate{
                billingMenu.Fill(language.Text,data);
                if(syncMenu!=null)syncMenu.Fill(language.Text);
                if(updates!=null)updates.Fill();
            };
            menu.Items.Add(new ToolStripSeparator());
            showLicense=menu.Items.Add("",null,delegate{ShowLicense();});
            quit=menu.Items.Add("",null,delegate{ExitThread();});
            ApplyLanguage();
            tray.MouseClick+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left)OpenDetails();};
            IntPtr ownDispatcher=ui.Handle;
            routes=new RouteWatch(Source.DefaultHome,OnRoute);
            pulse.Interval=48;pulse.Tick+=Tick;pulse.Start();Tick(null,EventArgs.Empty);
        }
        void InvalidatePrice(){
            nextPoll=nextInfo=0;
            tipKey=viewKey="";
        }
        void BillingChanged(){
            if(!billing.Save())
                tray.ShowBalloonTip(3500,"Codex Token Meter",language.Text.T("费用偏好仅对本次运行生效。","Cost preferences apply until the meter exits."),ToolTipIcon.Warning);
            nextRates=0;
            InvalidatePrice();
        }
        void UpdatePrices(bool manual){
            if(!manual&&!billing.Online)return;
            prices.Refresh(manual,Post,delegate{
                InvalidatePrice();
                if(manual){
                    bool ok=!prices.PriceOffline&&!prices.FxOffline;
                    string message=ok?language.Text.T("价格和汇率已更新。","Prices and exchange rates updated."):
                        language.Text.T("部分数据源不可用，已保留最近有效报价。","Some data is unavailable. Previous rates are still in use.");
                    tray.ShowBalloonTip(3000,"Codex Token Meter",message,ok?ToolTipIcon.Info:ToolTipIcon.Warning);
                }
            });
        }
        void CheckRates(long now){
            if(now<nextRates)return;
            nextRates=now+5000;
            UpdatePrices(false);
            try{
                string path=Path.Combine(Source.DefaultHome,"config.toml");
                DateTime stamp=File.GetLastWriteTimeUtc(path);
                if(stamp!=configWrite){
                    configWrite=stamp;
                    string value=BillingSettings.ReadTier(path);
                    if(value!=billing.ConfiguredTier){billing.ConfiguredTier=value;InvalidatePrice();}
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        void AddLanguage(LanguageMode mode,string caption){
            var item=new ToolStripMenuItem(caption);
            item.Click+=delegate{
                bool saved=language.Choose(mode);
                ApplyLanguage();
                if(!saved)tray.ShowBalloonTip(3500,"Codex Token Meter",language.Text.SaveFailed,ToolTipIcon.Warning);
            };
            choices[(int)mode]=item;
            languages.DropDownItems.Add(item);
        }
        void ApplyLanguage(){
            UiText text=language.Text;
            showDetails.Text=text.MenuDetails;
            compact.Text=text.Compact;turn.Text=text.TurnOnly;pause.Text=text.Pause;
            languages.Text=text.Language;choices[(int)LanguageMode.Auto].Text=text.Automatic;
            for(int i=0;i<choices.Length;i++)choices[i].Checked=i==(int)language.Mode;
            showLicense.Text=text.License;quit.Text=text.Exit;
            if(card!=null && !card.IsDisposed)card.SetLanguage(text);
            viewKey=tipKey="";nextInfo=0;
        }
        ToolStripMenuItem Option(){
            var item=new ToolStripMenuItem{CheckOnClick=true};
            item.CheckedChanged+=delegate{viewKey="";nextLocate=0;nextInfo=0;};menu.Items.Add(item);return item;
        }
        void OpenDetails() {
            if(card!=null && !card.IsDisposed){card.Activate();return;}
            card=new Details(data,dark,language.Text,CurrencyRate,prices.Prices.Date);card.ShowNearTray();
        }
        void ShowLicense() {
            if(license!=null && !license.IsDisposed){
                if(license.WindowState==FormWindowState.Minimized)license.WindowState=FormWindowState.Normal;
                license.Activate();return;
            }
            string text;
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("LICENSE"))
            using(var reader=new StreamReader(stream,Encoding.UTF8))
                text=reader.ReadToEnd().Replace("\r\n","\n").Replace("\n",Environment.NewLine);
            var area=Screen.FromPoint(Cursor.Position).WorkingArea;
            license=new Form{Text="Codex Token Meter  ·  MITNC-1.0",Icon=icon,
                StartPosition=FormStartPosition.CenterScreen,MinimumSize=new Size(340,220),
                Size=new Size(Math.Min(820,area.Width-36),Math.Min(690,area.Height-36))};
            var box=new TextBox{Dock=DockStyle.Fill,ReadOnly=true,Multiline=true,
                ScrollBars=ScrollBars.Vertical,WordWrap=true,Text=text,BackColor=SystemColors.Window,
                Font=SystemFonts.MessageBoxFont,BorderStyle=BorderStyle.None};
            license.BackColor=SystemColors.Window;license.Padding=new Padding(16);
            license.Controls.Add(box);
            license.Show();box.Select(0,0);
        }
        void Post(Action a) {
            if(closing)return;
            try{ui.BeginInvoke(new MethodInvoker(delegate{if(!closing)a();}));}catch(InvalidOperationException){}
        }
        void OnRoute(string id,long total,long started){
            Post(delegate{
                if(selected==id)return;
                selected=id;
                Usage copy;
                if(id=="")data=new Usage{Status="route"};
                else {
                    if(recent.TryGetValue(id,out copy))copy=copy.Copy();
                    else copy=new Usage{Id=id,Local=true,Running=true,Status="fast"};
                    if(total>copy.Total){copy.Total=total;copy.Breakdown=false;}
                    data=copy;
                }
                nextPoll=nextInfo=nextLocate=0;viewKey="";
                Tick(null,EventArgs.Empty);
                switches++;
                lastSwitchMs=(long)Math.Round(1000.0*(Stopwatch.GetTimestamp()-started)/Stopwatch.Frequency);
            });
        }
        void Accept(Usage next){
            if(!next.Local)return;
            if(!recent.ContainsKey(next.Id)||recent[next.Id].Total<=next.Total){
                recent[next.Id]=next;visited.Remove(next.Id);visited.AddFirst(next.Id);
                if(visited.Count>6){recent.Remove(visited.Last.Value);visited.RemoveLast();}
            }
            if(next.Id!=selected){nextPoll=0;return;}
            if(next.Total<data.Total&&next.Status=="pending")return;
            bool repaint=data.Total!=next.Total||data.Running!=next.Running||data.Status!=next.Status||
                next.LastAt!=data.LastAt||data.HasSample!=next.HasSample||next.Turn!=data.Turn||
                next.MaxContext!=data.MaxContext||next.LastContext!=data.LastContext||next.Bill.TotalUsd!=data.Bill.TotalUsd||
                next.Bill.Tier!=data.Bill.Tier||next.Bill.Priced!=data.Bill.Priced;
            if(syncMenu!=null&&data.Running&&!next.Running)syncMenu.TurnFinished();
            data=next;
            if(repaint){nextInfo=0;tipKey="";Tick(null,EventArgs.Empty);}
        }
        void Request(){
            if(Interlocked.CompareExchange(ref reading,1,0)!=0)return;
            PriceBook table=prices.Prices;string tier=billing.FallbackTier;
            ThreadPool.QueueUserWorkItem(delegate {
                try {
                    Usage next=null;
                    lock(readLock) {if(!closing)next=source.Poll(table,tier);}
                    if(next!=null)Post(delegate{
                        if(table!=prices.Prices||tier!=billing.FallbackTier)nextPoll=0;
                        else Accept(next);
                    });
                }catch{}
                finally {Interlocked.Exchange(ref reading,0);}
            });
        }
        void Clear(string reason){
            CloseTip();
            state=reason;label="";display.Hide();locate.OwnInk=null;viewKey="";
        }
        void CloseTip(){
            tooltip.Hide();tipKey="";hoverDelay.Reset();
        }
        void Hover(Usage u,long now,float dpi) {
            if(!display.Showing){CloseTip();return;}
            Point pointer=Cursor.Position;
            if(!hoverDelay.WantsCard(display.Bounds,pointer,now,tooltip.Showing)){
                if(tooltip.Showing)CloseTip();
                return;
            }
            string key=viewKey+"/"+u.LastAt.Ticks+"/"+u.Total+"/"+u.Running+"/"+u.Status+"/"+u.ContextText;
            if(key==tipKey && tooltip.Showing)return;
            Rectangle available=Rectangle.Intersect(client,Screen.FromPoint(pointer).WorkingArea);
            using(PaintResult popup=Details.Floating(display.Bounds,available,dpi,u,dark,language.Text,CurrencyRate,prices.Prices.Date)){
                if(popup==null||HostWindow.GetForegroundWindow()!=owner){CloseTip();return;}
                if(!tooltip.Showing)hints++;
                tooltip.Paint(popup);tipKey=key;
            }
        }
        void Tick(object sender,EventArgs e){
            if(closing)return;
            try {
                if(exit.WaitOne(0)){ExitThread();return;}
                if(recheck.WaitOne(0))lifetime.Reopening(clock.ElapsedMilliseconds);
                if(lifetime.Ended(clock.ElapsedMilliseconds)){ExitThread();return;}
                if(details.WaitOne(0))OpenDetails();
                long now=clock.ElapsedMilliseconds;
                int viewFlags=(compact.Checked?1:0)|(turn.Checked?2:0)|(pause.Checked?4:0);
                if(updates!=null&&updates.Tick(now,menu.Visible||tooltip.Showing||(card!=null&&card.Visible)||(license!=null&&license.Visible),viewFlags)){
                    ExitThread();return;
                }
                CheckRates(now);
                if(syncMenu!=null)syncMenu.Check();
                IntPtr hwnd;Rectangle bounds;float dpi;
                bool foreground=HostWindow.TryRead(out hwnd,out bounds,out dpi);
                routes.Foreground(foreground);
                if(foreground && (hwnd!=owner || client!=bounds)) {
                    anchor=null;Clear("resize");nextLocate=0;
                    if(hwnd!=owner){nextPoll=0;notFound=0;}
                    owner=hwnd;client=bounds;
                }
                if(now>=nextPoll && selected!=""){Request();nextPoll=now+(foreground?145:1550);}
                Usage u=data;
                if(!foreground) {
                    Clear("background");anchor=null;owner=IntPtr.Zero;nextLocate=0;
                } else if(pause.Checked)Clear("paused");
                else if(!u.Local)Clear(u.Status);
                else {
                    if(now>=nextLocate) {
                        PixelBand band=PixelBand.FromHost(bounds,dpi,anchor);
                        if(stats!=null && display.Showing && locate.OwnInk!=null && band!=null)VerifyInk(hwnd,band);
                        Anchor found=locate.Find(band,display.Bounds);
                        if(found==null && anchor!=null)found=locate.Find(PixelBand.FromHost(bounds,dpi,null),display.Bounds);
                        if(found!=null){
                            lastMatch=now;
                            if(language.Observe(found))ApplyLanguage();
                        }
                        else if(anchor!=null && now-lastMatch<2000)found=anchor;
                        nextLocate=now+(found==null?((++notFound>6)?800:230):370);
                        anchor=found;if(anchor!=null){notFound=0;signs++;}
                    }
                    if(anchor==null)Clear("anchor-wait");
                    else if(HostWindow.GetForegroundWindow()!=hwnd)Clear("background");
                    else {
                        dark=anchor.Background.GetBrightness()<.54f;
                        DrawIfChanged(u,hwnd,now);
                        Hover(u,now,dpi);
                    }
                }
                if(now>=nextInfo){
                    nextInfo=now+480;UpdateInfo(u);
                }
            }catch(Exception problem){Clear("retry-"+problem.GetType().Name);anchor=null;nextLocate=clock.ElapsedMilliseconds+500;UpdateInfo(data);}
        }
        void DrawIfChanged(Usage u,IntPtr hwnd,long tick) {
            DateTime now=DateTime.UtcNow;
            FxRate fx=CurrencyRate;
            string code=u.Id+";"+(turn.Checked&&!u.HasTurn?"—":(turn.Checked?u.TurnTotal:u.Total).ToString(CultureInfo.InvariantCulture))+";"+Texts.Rate(u.Speed(now),false)+";"+Texts.Rate(u.Average,false)+";"+
                anchor.Text.ToString()+"/"+anchor.FreeRight+"/"+dark+"/"+compact.Checked+"/"+turn.Checked+"/"+language.Text.IsEnglish+"/"+anchor.English+
                "/"+CostDisplay.Amount(u,fx,turn.Checked,true);
            if(viewKey==code && display.Showing) {
                state="visible";return;
            }
            using(PaintResult row=Row.Build(anchor,u,now,compact.Checked,turn.Checked,language.Text,fx)) {
                if(row==null){Clear("no-room");return;}
                if(!client.Contains(row.Area)||HostWindow.GetForegroundWindow()!=hwnd){Clear("background");return;}
                display.Paint(row);locate.OwnInk=new PixelBand(row.Picture,row.At);viewKey=code;paints++;label=row.Label;
                state="visible";lastShown=tick;
                lastGood=anchor.Summary()+" "+row.Mode+" row="+row.Area+" pixels="+row.Picture.Width+"x"+row.Picture.Height;
            }
        }
        void VerifyInk(IntPtr hwnd,PixelBand current){
            // Runtime check on a point painted by the meter itself: the hit target must
            // still be the window underneath, even where a glyph is fully opaque.
            PixelBand own=locate.OwnInk;
            for(int y=0;y<own.H;y++)for(int x=0;x<own.W;x++){
                int pixel=own.Data[y*own.W+x];
                if(((uint)pixel>>24)<250)continue;
                Point pt=new Point(x+own.Origin.X,y+own.Origin.Y);
                if(PixelBand.Distance(pixel,current.Pixel(pt.X-current.Origin.X,pt.Y-current.Origin.Y))>8)continue;
                if(HostWindow.StillOn(hwnd,pt,IntPtr.Zero))verified++;
                return;
            }
        }
        void UpdateInfo(Usage u) {
            if(closing)return;
            string hint=language.Text.Tooltip(u,DateTime.UtcNow);
            string cost=CostDisplay.Amount(u,CurrencyRate);
            if(cost!="—" && hint.Length+cost.Length<60)hint+="  "+cost;
            if(hint.Length>=63)hint=hint.Substring(0,62);
            if(tray.Text!=hint)tray.Text=hint;
            if(card!=null && !card.IsDisposed)card.RefreshData(u,CurrencyRate,prices.Prices.Date);
            if(stats==null)return;
            string s=state+"    "+label+"\n"+u.DebugView()+"\n"+"checks="+signs+" draws="+paints+" visibleAndPassThrough="+verified+" hints="+hints+" hovers="+tooltip.Showing+" switches="+switches+" latestRenderMs="+lastSwitchMs+" lastShown="+lastShown+" ms  "+lastGood;
            if(s==previousStatus)return;
            try {
                byte[] bytes=Encoding.UTF8.GetBytes(s);int n=Math.Min(4088,bytes.Length);
                stats.Write(0,0);stats.WriteArray(4,bytes,0,n);stats.Write(0,n);previousStatus=s;
            } catch{}
        }
        protected override void ExitThreadCore(){
            if(closing)return;
            closing=true;pulse.Stop();tooltip.Hide();display.Hide();tray.Visible=false;
            base.ExitThreadCore();
        }
        protected override void Dispose(bool disposing){
            if(disposing){
                // WinForms can dispose the ApplicationContext as Run unwinds.
                // A later using-block disposal must not touch the released wait handles.
                if(Interlocked.Exchange(ref disposeStarted,1)!=0)return;
                closing=true;pulse.Stop();if(updates!=null)updates.Dispose();if(syncMenu!=null)syncMenu.Dispose();
                routes.Dispose();ui.Dispose();pulse.Dispose();tray.Visible=false;tray.Dispose();icon.Dispose();menu.Dispose();tooltip.Dispose();display.Dispose();
                if(card!=null&&!card.IsDisposed)card.Close();
                if(license!=null&&!license.IsDisposed)license.Close();
                exit.Dispose();details.Dispose();recheck.Dispose();if(stats!=null)stats.Dispose();if(diagnostic!=null)diagnostic.Dispose();
                lock(readLock)source.Dispose();
            }base.Dispose(disposing);
        }
    }
}
