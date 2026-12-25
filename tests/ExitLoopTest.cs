using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Forms;
using CodexTokenMeter;

class ExitLoopTest {
    sealed class TestWindow : NativeWindow,IDisposable {
        internal TestWindow(){
            var cp=new CreateParams();
            cp.Style=unchecked((int)0x90000000);
            cp.Caption="Token Meter lifetime fixture";
            cp.Width=900;cp.Height=420;cp.X=-24000;cp.Y=-24000;
            CreateHandle(cp);
        }
        public void Dispose(){if(Handle!=IntPtr.Zero)DestroyHandle();}
    }
    [STAThread] static int Main(string[] args){
        if(args.Length!=1)return 3;
        Environment.SetEnvironmentVariable("CODEX_HOME",args[0],EnvironmentVariableTarget.Process);
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        int current;
        using(var p=Process.GetCurrentProcess())current=p.Id;
        var source=new DesktopWindows(delegate{return new HashSet<int>{current};});
        using(var host=new TestWindow()) {
            if(source.Read()!=Presence.Open)return 4;
            Stopwatch sw=new Stopwatch();
            var settings=new LanguageSettings(null,System.Globalization.CultureInfo.InvariantCulture);
            var billing=new BillingSettings(null,"USD",null);
            using(var close=new Timer{Interval=250})using(var limit=new Timer{Interval=7000})using(var widget=new Widget(false,source,settings,billing)){
                close.Tick+=delegate{close.Stop();host.Dispose();sw.Restart();};
                limit.Tick+=delegate{limit.Stop();Application.ExitThread();};
                close.Start();limit.Start();Application.Run(widget);
            }
            sw.Stop();
            Console.WriteLine("Window destroyed -> actual meter message loop exit: "+sw.ElapsedMilliseconds+" ms");
            return sw.ElapsedMilliseconds>=1500 && sw.ElapsedMilliseconds<4500?0:1;
        }
    }
}
