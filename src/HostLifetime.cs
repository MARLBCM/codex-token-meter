using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace CodexTokenMeter {
    internal enum Presence { Missing, Starting, Open }
    internal interface IWindowSource {Presence Read();}
    internal sealed class DesktopWindows : IWindowSource {
        delegate bool EnumWindowProc(IntPtr h,IntPtr p);
        [StructLayout(LayoutKind.Sequential)] struct Rect {public int Left,Top,Right,Bottom;}
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowProc callback,IntPtr data);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rect rect);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,uint flag);
        [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int GetWindowLong(IntPtr h,int index);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
        static readonly int Session=GetSession();
        static int GetSession(){using(var p=Process.GetCurrentProcess())return p.SessionId;}
        IntPtr known;
        int knownPid;
        long lastValidated;
        internal static bool IsDesktopImage(string path){
            if(String.IsNullOrEmpty(path))return false;
            path=path.Replace('/','\\');
            bool store=path.IndexOf(@"\OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)>=0
                && (path.EndsWith(@"\app\ChatGPT.exe",StringComparison.OrdinalIgnoreCase)
                    || path.EndsWith(@"\app\Codex.exe",StringComparison.OrdinalIgnoreCase));
            return store||path.EndsWith(@"\Codex\Codex.exe",StringComparison.OrdinalIgnoreCase)
                        ||path.EndsWith(@"\Codex\app\Codex.exe",StringComparison.OrdinalIgnoreCase);
        }
        internal static bool IsDesktopProcess(Process p) {
            try{
                if(p.SessionId!=Session)return false;
                string name=p.ProcessName;
                return (String.Equals(name,"ChatGPT",StringComparison.OrdinalIgnoreCase)||String.Equals(name,"Codex",StringComparison.OrdinalIgnoreCase))
                    && IsDesktopImage(p.MainModule.FileName);
            }catch{return false;}
        }
        static bool NormalWindow(IntPtr h,out int pid) {
            pid=0;
            if(h==IntPtr.Zero || !IsWindowVisible(h) || GetWindow(h,4)!=IntPtr.Zero)return false;
            int flags=GetWindowLong(h,-20);
            if((flags & 0x08000080)!=0)return false; // exclude non-activating overlays and tool windows
            if(!IsIconic(h)){
                Rect r;if(!GetWindowRect(h,out r) || r.Right-r.Left<260 || r.Bottom-r.Top<160)return false;
            }
            return GetWindowThreadProcessId(h,out pid)!=0;
        }
        static HashSet<int> RunningDesktopApps(){
            var hosts=new HashSet<int>();
            foreach(string name in new string[]{"ChatGPT","Codex"}) {
                foreach(Process p in Process.GetProcessesByName(name))using(p) {
                    if(IsDesktopProcess(p))hosts.Add(p.Id);
                }
            }
            return hosts;
        }
        readonly Func<HashSet<int>> candidates;
        internal DesktopWindows():this(RunningDesktopApps){}
        internal DesktopWindows(Func<HashSet<int>> provider){candidates=provider;}
        public Presence Read(){
            int pid;
            long now=Stopwatch.GetTimestamp();
            if(NormalWindow(known,out pid) && pid==knownPid && now-lastValidated<Stopwatch.Frequency*15)return Presence.Open;
            HashSet<int> hosts=candidates();
            known=IntPtr.Zero;knownPid=0;
            if(hosts.Count==0)return Presence.Missing;
            EnumWindows(delegate(IntPtr h,IntPtr ignored){
                int current;
                if(!NormalWindow(h,out current)||!hosts.Contains(current))return true;
                known=h;knownPid=current;return false;
            },IntPtr.Zero);
            lastValidated=now;
            return known==IntPtr.Zero?Presence.Starting:Presence.Open;
        }
    }

    // Window ownership, not the conversation, keyboard focus, or foreground state,
    // determines when the tray icon and the background readers are disposed.
    internal sealed class Lifetime {
        readonly IWindowSource windows;
        internal const int StartupLimit=45000,CloseGrace=1800,Interval=320;
        long next,missingSince=-1,reopenUntil;
        bool seen;
        internal Lifetime(IWindowSource source){windows=source;}
        internal void Reopening(long now){reopenUntil=now+5000;next=0;}
        internal bool Ended(long now){
            if(now<next)return false;next=now+Interval;
            Presence state=windows.Read();
            if(state==Presence.Open){seen=true;missingSince=-1;reopenUntil=0;return false;}
            if(now<reopenUntil)return false;
            if(!seen && state==Presence.Starting)return now>=StartupLimit;
            if(missingSince<0)missingSince=now;
            return now-missingSince>=CloseGrace;
        }
        internal static bool AwaitWindow(IWindowSource source,int maxMs){
            var time=Stopwatch.StartNew();bool everRunning=false;long goneAt=-1;
            do {
                Presence state=source.Read();
                if(state==Presence.Open)return true;
                if(state==Presence.Starting){everRunning=true;goneAt=-1;}
                else if(everRunning){
                    if(goneAt<0)goneAt=time.ElapsedMilliseconds;
                    if(time.ElapsedMilliseconds-goneAt>1900)return false;
                }
                if(time.ElapsedMilliseconds>=maxMs)return false;
                Thread.Sleep(190);
            }while(true);
        }
    }
}
