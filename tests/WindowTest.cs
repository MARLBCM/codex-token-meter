using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using CodexTokenMeter;

class WindowTest {
    // Only our own off-screen test windows. Real Codex is never sent an input or a close command.
    sealed class MockMain : NativeWindow, IDisposable {
        [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr hwnd,int cmd);
        [DllImport("user32.dll")]internal static extern bool IsIconic(IntPtr hwnd);
        internal MockMain(){
            var cp=new CreateParams();
            cp.Style=unchecked((int)0x80000000);cp.Caption="Meter lifecycle test";cp.Width=680;cp.Height=410;
            cp.X=-25000;cp.Y=-25000;CreateHandle(cp);
            ShowWindow(Handle,8);
        }
        internal void Minimize(){ShowWindow(Handle,7);}
        internal void Hide(){ShowWindow(Handle,0);}
        internal void Restore(){ShowWindow(Handle,8);}
        public void Dispose(){if(Handle!=IntPtr.Zero)DestroyHandle();}
    }
    static int checks,errors;
    static void Check(bool ok,string name){checks++;if(!ok){Console.WriteLine("FAIL "+name);errors++;}}
    static int self;
    static HashSet<int> Target(){return new HashSet<int>{self};}
    [STAThread] static int Main(string[] args){
        using(var p=Process.GetCurrentProcess())self=p.Id;
        var scanner=new DesktopWindows(Target);
        var gate=new Lifetime(scanner);
        Check(scanner.Read()==Presence.Starting,"no window yet");
        using(var one=new MockMain()){
            Check(scanner.Read()==Presence.Open,"visible window");
            Check(!gate.Ended(0),"attached");
            one.Minimize();Check(MockMain.IsIconic(one.Handle),"actually minimized");
            Check(scanner.Read()==Presence.Open&&!gate.Ended(11000),"minimized keeps meter");
            one.Restore();Check(scanner.Read()==Presence.Open,"restored");
            using(var two=new MockMain()){
                one.Dispose();
                Check(scanner.Read()==Presence.Open&&!gate.Ended(18000),"second window survives");
                two.Hide();Check(scanner.Read()==Presence.Starting,"background only");
                Check(!gate.Ended(18600),"tolerates brief hide");
                two.Restore();Check(!gate.Ended(19400),"restored while waiting");
            }
        }
        Check(scanner.Read()==Presence.Starting,"last top-level window gone");
        Check(!gate.Ended(20100)&&gate.Ended(22300),"close after grace");
        Console.WriteLine("Window tests: "+(checks-errors)+"/"+checks);
        return errors==0?0:1;
    }
}
