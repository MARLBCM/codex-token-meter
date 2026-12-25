using System;
using System.IO;
using System.Threading;
using System.Diagnostics;

namespace CodexTokenMeter {
    // A small, independent read-only connection for tab changes. Never waits for a history scan.
    internal sealed class RouteWatch : IDisposable {
        readonly string home;
        readonly AutoResetEvent changed=new AutoResetEvent(false);
        readonly Action<string,long,long> notify;
        readonly Thread loop;
        FileSystemWatcher watch;
        volatile bool stop,front;
        int disposed;
        public RouteWatch(string path,Action<string,long,long> callback) {
            home=path;notify=callback;
            try {
                watch=new FileSystemWatcher(path,".codex-global-state.sqlite*");
                watch.NotifyFilter=NotifyFilters.LastWrite|NotifyFilters.Size|NotifyFilters.FileName;
                watch.Changed+=OnWrite;watch.Created+=OnWrite;watch.Deleted+=OnWrite;watch.Renamed+=OnWrite;
                watch.EnableRaisingEvents=true;
            }catch{if(watch!=null)watch.Dispose();watch=null;}
            loop=new Thread(Run){IsBackground=true,Name="Codex active conversation"};
            loop.Start();
        }
        void OnWrite(object sender,FileSystemEventArgs e){
            if(!stop && front)try{changed.Set();}catch(ObjectDisposedException){}
        }
        internal void Foreground(bool value){if(value==front)return;front=value;if(value)changed.Set();}
        void Run(){
            string last=null;int failures=0;
            using(Source db=new Source(home)){
                while(!stop){
                    // One display frame or less on a 60 Hz desktop, even when a WAL
                    // writer keeps the file open and NTFS emits no change notification.
                    int delay=front?9:1150;
                    try {
                        long t=Stopwatch.GetTimestamp();
                        string id=db.ReadRoute();
                        if(id!=last){
                            long total=0;
                            if(id!="")try{total=db.Peek(id);}catch(IOException){db.Dispose();}
                            last=id;notify(id,total,t);
                        }
                        failures=0;
                    } catch (Exception){
                        db.Dispose();failures++;
                        if(failures==20 && last!=""){last="";notify("",0,Stopwatch.GetTimestamp());}
                        delay=failures<3?10:(failures<20?70:1000);
                    }
                    changed.WaitOne(delay);
                }
            }
        }
        public void Dispose(){
            if(Interlocked.Exchange(ref disposed,1)!=0)return;
            stop=true;
            if(watch!=null){watch.EnableRaisingEvents=false;watch.Dispose();}
            changed.Set();if(loop.Join(1000))changed.Dispose();
        }
    }
}
