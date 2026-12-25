using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Globalization;
using CodexTokenMeter;

// Synthetic files only. The test does not open the actual user's profile.
class FixtureDb : IDisposable {
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_open_v2(byte[] file,out IntPtr db,int flags,IntPtr vfs);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_close_v2(IntPtr db);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_exec(IntPtr db,byte[] sql,IntPtr callback,IntPtr arg,IntPtr err);
    IntPtr handle;
    public FixtureDb(string file) {
        if(File.Exists(file))throw new IOException("Fixture already exists");
        if(sqlite3_open_v2(Encoding.UTF8.GetBytes(file+"\0"),out handle,6,IntPtr.Zero)!=0)throw new Exception("fixture db");
        Exec("PRAGMA busy_timeout=1000; PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL;");
    }
    public void Exec(string sql){
        int rc=sqlite3_exec(handle,Encoding.UTF8.GetBytes(sql+"\0"),IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        if(rc!=0)throw new Exception("fixture write "+rc);
    }
    public void Dispose(){sqlite3_close_v2(handle);}
}
class UsageTest {
    static int count,errors;
    const string A="aaaa0000-0000-4000-8000-000000000001",B="bbbb0000-0000-4000-8000-000000000002";
    static readonly DateTime start=new DateTime(2026,1,1,9,0,0,DateTimeKind.Utc);
    static readonly UTF8Encoding utf8=new UTF8Encoding(false);
    static void Check(bool ok,string msg){count++;if(!ok){Console.WriteLine("FAIL "+msg);errors++;}}
    static bool Eq(double? value,double expected){return value.HasValue&&Math.Abs(expected-value.Value)<.00001;}
    static string Quote(string v){return "'"+v.Replace("'","''")+"'";}
    static string Date(double t){return start.AddSeconds(t).ToString("yyyy-MM-ddTHH:mm:ss.fffZ",CultureInfo.InvariantCulture);}
    static string Row(double t,string type,string payload){
        return "{\"timestamp\":\""+Date(t)+"\",\"ordinal\":4,\"type\":\""+type+"\",\"payload\":"+payload+"}\n";
    }
    static string Event(double t,string kind,string turn) {
        return Row(t,"event_msg","{\"type\":\""+kind+"\",\"turn_id\":\""+turn+"\"}");
    }
    static string Amt(int input,int output) {
        return "{\"input_tokens\":"+input+",\"output_tokens\":"+output+",\"cached_input_tokens\":"+input/2+",\"reasoning_output_tokens\":"+output/2+",\"total_tokens\":"+(input+output)+"}";
    }
    static string UsageRecord(double t,string id,int input,int output,int delta,string turn) {
        return Row(t,"token_usage_record","{\"thread_id\":\""+id+"\",\"turn_id\":\""+turn+"\",\"usage\":"+Amt(input,delta)+",\"thread_token_usage\":"+Amt(input,output)+",\"turn_token_usage\":"+Amt(input,delta)+"}");
    }
    static string Count(double t,int input,int output,int delta) {
        return Row(t,"event_msg","{\"type\":\"token_count\",\"info\":{\"total_token_usage\":"+Amt(input,output)+",\"last_token_usage\":"+Amt(input,delta)+",\"model_context_window\":200000}}");
    }
    static void Feed(Tail t,string text) {byte[] bytes=utf8.GetBytes(text);t.Feed(bytes,bytes.Length);}
    static string FileName(string home,string id){return Path.Combine(home,"sessions","rollout-2026-01-01T09-00-00-"+id+".jsonl");}
    static void WriteRoute(FixtureDb route,string id) {
        string r=id==""?"/settings":"/local/"+id;
        route.Exec("UPDATE settings SET value="+Quote("{\"route\":\""+r+"\"}")+" WHERE key='desktop-last-route-v1';");
    }
    static int Main(string[] args) {
        string home=Path.GetFullPath(Path.Combine(args[0],"case-"+Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(Path.Combine(home,"sessions"));
        var t=new Tail("",A);
        Feed(t,Event(0,"task_started","one"));
        var d=t.Meter.Data;
        Check(d.Running && !d.Speed(start).HasValue,"new turn with no observations");
        string record=UsageRecord(2,A,900,120,120,"one");
        Feed(t,record.Substring(0,120));
        Check(d.Total==0,"partial JSON ignored");
        Feed(t,record.Substring(120));
        Check(d.Total==1020&&d.Cache==450&&d.Reasoning==60,"no double counting cache or reasoning");
        Check(Eq(d.Average,60)&&Eq(d.LastRate,60),"first rate");
        Feed(t,Count(12,900,120,120));
        Check(d.Total==1020&&Eq(d.Average,60),"matching token_count not charged twice");
        Feed(t,UsageRecord(14,A,1500,200,80,"one")+Count(15,1500,200,80));
        Check(d.Total==1700 && Eq(d.Average,50) && Eq(d.LastRate,50),"10s tool wait excluded");
        Feed(t,Event(16,"task_complete","one"));
        Check(!d.Running&&Eq(d.Speed(start.AddSeconds(18)),0)&&Eq(d.Average,50),"idle keeps mean, not instantaneous speed");
        Feed(t,Event(6000,"task_started","two")+UsageRecord(6001,A,2000,300,100,"two"));
        Check(d.HasSample&&Eq(d.LastRate,100)&&Eq(d.Average,60)&&d.MeasuredSeconds==5,"session not turn, time-weighting and idle exclusion");
        Feed(t,UsageRecord(6005,B,7000,2500,200,"two"));
        Check(d.Total==2300&&d.Output==300,"foreign record ignored");
        Feed(t,"{\n"+new string('x',300000)+"\n"+Event(6006,"turn_aborted","two"));
        Check(!d.Running&&d.Total==2300,"truncated and oversize lines");
        var legacy=new Tail("",B);
        Feed(legacy,(Event(0,"task_started","abc")+Count(1,20,40,40)+Count(3,80,100,60)).Replace("\"ordinal\":4,",""));
        Check(legacy.Meter.Data.Total==180&&Eq(legacy.Meter.Data.Average,100d/3),"legacy records");
        Check(legacy.Meter.Data.MaxContext==200000,"context field");
        var context=new Tail("",A);
        Check(context.Meter.Data.ContextText=="—","no invented window before telemetry");
        Feed(context,Row(0,"event_msg","{\"type\":\"task_started\",\"turn_id\":\"first\",\"model_context_window\":258400}"));
        Check(context.Meter.Data.ContextText=="— / 258,400","expose limit before first usage record");
        Feed(context,Count(1,45000,1200,1200).Replace("200000","258400"));
        Check(context.Meter.Data.ContextText=="46,200 / 258,400","last call and default effective context");
        Feed(context,Row(2,"event_msg","{\"type\":\"task_started\",\"turn_id\":\"next\",\"model_context_window\":828400}"));
        Check(context.Meter.Data.ContextText=="46,200 / 828,400" && context.Meter.Data.Total==46200,"new limit before next count");
        Feed(context,Count(3,45000,1200,1200).Replace("200000","950000"));
        Check(context.Meter.Data.ContextText=="46,200 / 950,000" && context.Meter.Data.Total==46200,"limit-only change without duplicate usage");
        Check(Wire.LocalRoute("{\"route\":\"/local/"+A+"?p=1\"}")==A,"valid route");
        Check(Wire.LocalRoute("\"/local/"+A+"\"")==A,"JSON string route");
        Check(Wire.LocalRoute("/codex/local/"+B+"#panel")==B,"plain path");
        Check(Wire.LocalRoute("\"/local/../"+B+"\"")=="","malformed JSON string route");
        Check(Wire.LocalRoute("{\"route\":\"/settings\",\"row\":\""+A+"\"}")=="","unrelated page");
        Check(Wire.LocalRoute("{\"route\":\"/local/../"+A+"\"}")=="","malformed route");
        var pa=FileName(home,A);var pb=FileName(home,B);
        File.WriteAllText(pa,Event(0,"task_started","one")+record+Count(12,900,120,120),utf8);
        File.WriteAllText(pb,Event(0,"task_started","bbb")+UsageRecord(10,B,8000,300,300,"bbb")+Count(12,8000,300,300),utf8);
        using(var global=new FixtureDb(Path.Combine(home,".codex-global-state.sqlite")))
        using(var index=new FixtureDb(Path.Combine(home,"state_5.sqlite")))
        using(var hist=new FixtureDb(Path.Combine(home,"thread_history_1.sqlite")))
        using(var store=new Source(home)){
            global.Exec("CREATE TABLE settings(scope TEXT,key TEXT,value TEXT);INSERT INTO settings VALUES('test','desktop-last-route-v1','{}');");
            index.Exec("CREATE TABLE threads(id TEXT PRIMARY KEY,rollout_path TEXT,tokens_used INTEGER);INSERT INTO threads VALUES("+Quote(A)+","+Quote(pa)+",1020),("+Quote(B)+","+Quote(pb)+",8300);");
            hist.Exec("CREATE TABLE thread_turns(thread_id TEXT,turn_id TEXT,status TEXT,started_at INTEGER,rollout_ordinal INTEGER);INSERT INTO thread_turns VALUES("+Quote(A)+",'one','inProgress',0,0),("+Quote(B)+",'bbb','completed',1,1);");
            WriteRoute(global,A);
            var u=store.Poll();Check(u.Total==1020&&u.Running&&Eq(u.Average,60),"initial thread");
            Check(store.SafePath(@"\\?\"+pa,A)==pa && store.SafePath(pa,B)=="" && store.SafePath(Path.Combine(home,"..","x-"+A+".jsonl"),A)=="","log file allowlist");
            WriteRoute(global,B);u=store.Poll();Check(u.Id==B&&u.Total==8300&&!u.Running && Eq(u.Average,30),"second thread");
            File.AppendAllText(pa,UsageRecord(14,A,1500,200,80,"one"),utf8);
            Check(store.Poll().Total==8300,"updates elsewhere don't switch active conversation");
            WriteRoute(global,A);u=store.Poll();
            Check(u.Total==1700&&Eq(u.Average,50),"inactive updates when returning");
            for(int i=0;i<12;i++)File.AppendAllText(pa,"{\"timestamp\":\""+Date(16)+"\",\"type\":\"response_item\",\"payload\":{\"type\":\"message\",\"content\":\""+new string('a',140000)+"\"}}\n",utf8);
            File.AppendAllText(pa,Count(16,1500,200,80)+UsageRecord(17,A,1600,300,100,"one"),utf8);
            using(var fresh=new Source(home)){
                var n=fresh.Poll();
                Check(n.Total==1900&&Eq(n.Average,60)&&n.MeasuredOutput==300,"complete file vs tail-only mean");
            }
            Check(Eq(store.Poll().Average,60),"incremental average");
            WriteRoute(global,"");Check(!store.Poll().Local,"settings must not show old thread");
            WriteRoute(global,A);
            using(var noticed=new AutoResetEvent(false)) {
                string selected="";long peek=0;
                using(var watcher=new RouteWatch(home,delegate(string id,long amount,long workerStart){selected=id;peek=amount;noticed.Set();})){
                    watcher.Foreground(true);Check(noticed.WaitOne(2000)&&selected==A,"first detection");
                    var times=new List<double>();var timer=new Stopwatch();
                    for(int i=0;i<64;i++) {
                        string id=(i%2==0)?B:A;long expected=(i%2==0)?8300:1020;
                        timer.Restart();WriteRoute(global,id);
                        bool got=noticed.WaitOne(1600);double ms=timer.Elapsed.TotalMilliseconds;
                        Check(got&&selected==id&&peek==expected,"switch "+i);
                        if(!got)break;
                        times.Add(ms);
                    }
                    times.Sort();
                    if(times.Count>0)Console.WriteLine("SQLite WAL commit-to-read including write, "+times.Count+" switches: median="+times[times.Count/2].ToString("0.00")+" ms, p95="+times[(int)(times.Count*.95)].ToString("0.00")+" ms, maximum="+times[times.Count-1].ToString("0.00")+" ms");
                }
            }
        }
        // Remove only this run's two fake log files and three fixture databases.
        foreach(string file in new[]{pa,pb,Path.Combine(home,".codex-global-state.sqlite"),Path.Combine(home,"state_5.sqlite"),Path.Combine(home,"thread_history_1.sqlite")}){
            if(File.Exists(file))File.Delete(file);
        }
        if(Directory.GetFileSystemEntries(Path.Combine(home,"sessions")).Length==0)Directory.Delete(Path.Combine(home,"sessions"));
        if(Directory.GetFileSystemEntries(home).Length==0)Directory.Delete(home);
        Console.WriteLine("Meter and routing tests: "+(count-errors)+"/"+count);
        return errors==0?0:1;
    }
}
