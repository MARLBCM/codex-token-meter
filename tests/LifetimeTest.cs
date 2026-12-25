using System;
using System.Diagnostics;
using System.Threading;
using CodexTokenMeter;
class LifetimeTest {
    sealed class State : IWindowSource {
        internal Presence Value;
        public Presence Read(){return Value;}
    }
    static int tests,errors;
    static void Check(bool ok,string what){tests++;if(!ok){errors++;Console.WriteLine("FAIL "+what);}}
    static int Main(string[] args){
        var windows=new State{Value=Presence.Open};
        var life=new Lifetime(windows);
        Check(DesktopWindows.IsDesktopImage(@"C:\Program Files\WindowsApps\OpenAI.Codex_26.1218.6710.0_x64__2p2nqsd0c76g0\app\ChatGPT.exe"),"desktop package");
        Check(DesktopWindows.IsDesktopImage(@"C:\Program Files\WindowsApps\OpenAI.Codex_30.1.0.0_x64__2p2nqsd0c76g0\app\Codex.exe"),"app version not hardcoded");
        Check(!DesktopWindows.IsDesktopImage(@"C:\Program Files\WindowsApps\OpenAI.Codex_26.1218.6710.0_x64__2p2nqsd0c76g0\app\resources\codex.exe"),"CLI helper must not own app");
        Check(!DesktopWindows.IsDesktopImage(@"C:\OtherApp\ChatGPT.exe"),"different host");
        Check(!DesktopWindows.IsDesktopImage(@"C:\Users\Demo\CodexTokenMeter.exe"),"meter never owns itself");
        Check(Lifetime.AwaitWindow(windows,0),"immediate window");
        Check(!life.Ended(0),"active");
        Check(!life.Ended(370000),"leaving foreground or minimizing an open window");
        windows.Value=Presence.Missing;
        Check(!life.Ended(371000),"briefly replacing the window");
        windows.Value=Presence.Open;
        Check(!life.Ended(371800),"surviving second window");
        windows.Value=Presence.Starting;
        Check(!life.Ended(372200),"all windows closed but helper remains");
        Check(!life.Ended(373000),"within grace interval");
        Check(life.Ended(374200),"helper does not keep meter alive");
        windows.Value=Presence.Open;
        life=new Lifetime(windows);
        Check(!life.Ended(0),"open before complete shutdown");
        windows.Value=Presence.Missing;
        Check(!life.Ended(500)&&life.Ended(2500),"host gone");
        Check(!Lifetime.AwaitWindow(windows,0),"missing app does not attach");
        life=new Lifetime(windows); windows.Value=Presence.Starting;
        Check(!life.Ended(0)&&!life.Ended(30000),"cold startup");
        windows.Value=Presence.Open;
        Check(!life.Ended(31700),"window created");
        windows.Value=Presence.Missing;
        Check(!life.Ended(32400),"fast restart");
        life.Reopening(33000);
        Check(!life.Ended(34800),"give a restart time to open");
        windows.Value=Presence.Open;
        Check(!life.Ended(36600),"new process replaces old one");
        windows.Value=Presence.Starting;
        life=new Lifetime(windows);
        Check(!life.Ended(0)&&life.Ended(46000),"startup timeout");
        if(Array.IndexOf(args,"--live")>=0){
            var watch=Stopwatch.StartNew();var current=new DesktopWindows();
            var presence=current.Read();Console.WriteLine("Actual host state: "+presence);
            Check(presence==Presence.Open,"active desktop found");
            for(int i=0;i<32;i++)Check(current.Read()==Presence.Open,"window cache");
            Console.WriteLine("33 window checks "+watch.ElapsedMilliseconds+" ms");
        }
        Console.WriteLine("Lifecycle tests: "+(tests-errors)+"/"+tests);
        return errors==0?0:1;
    }
}
