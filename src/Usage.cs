using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace CodexTokenMeter {
    // Windows ships SQLite. All handles are read-only, short queries are finalized immediately.
    internal sealed class LocalDb : IDisposable {
        [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_open_v2(byte[] path,out IntPtr db,int flags,IntPtr vfs);
        [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_close_v2(IntPtr db);
        [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_busy_timeout(IntPtr db,int ms);
        [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_prepare_v2(IntPtr db,byte[] sql,int len,out IntPtr stmt,IntPtr remainder);
        [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_bind_text(IntPtr stmt,int index,byte[] data,int n,IntPtr destroy);
        [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_step(IntPtr stmt);
        [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_text16(IntPtr stmt,int column);
        [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_column_count(IntPtr stmt);
        [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_finalize(IntPtr stmt);
        IntPtr handle;
        internal LocalDb(string path,int timeout=40) {
            if(!File.Exists(path))throw new FileNotFoundException();
            int rc=sqlite3_open_v2(Encoding.UTF8.GetBytes(path+"\0"),out handle,1,IntPtr.Zero);
            if(rc!=0){Dispose();throw new IOException("open:"+rc);}
            sqlite3_busy_timeout(handle,timeout);
        }
        public void Dispose(){if(handle!=IntPtr.Zero){sqlite3_close_v2(handle);handle=IntPtr.Zero;}}
        internal string[] Get(string sql,string parameter) {
            foreach(string[] row in Rows(sql,parameter))return row;
            return null;
        }
        internal IEnumerable<string[]> Rows(string sql,string parameter) {
            IntPtr stmt=IntPtr.Zero;
            try {
                int rc=sqlite3_prepare_v2(handle,Encoding.UTF8.GetBytes(sql+"\0"),-1,out stmt,IntPtr.Zero);
                if(rc!=0)throw new IOException("prepare:"+rc);
                if(parameter!=null) {
                    byte[] data=Encoding.UTF8.GetBytes(parameter);
                    if(sqlite3_bind_text(stmt,1,data,data.Length,new IntPtr(-1))!=0)throw new IOException("bind");
                }
                while((rc=sqlite3_step(stmt))==100){
                    string[] row=new string[sqlite3_column_count(stmt)];
                    for(int i=0;i<row.Length;i++){IntPtr p=sqlite3_column_text16(stmt,i); row[i]=p==IntPtr.Zero?"":Marshal.PtrToStringUni(p);}
                    yield return row;
                }
                if(rc!=101)throw new IOException("step:"+rc);
            } finally {if(stmt!=IntPtr.Zero)sqlite3_finalize(stmt);}
        }
    }

    internal static class Wire {
        internal static string Str(IDictionary<string,object> obj,string key){
            object value;return obj!=null && obj.TryGetValue(key,out value) && value!=null?value.ToString():"";
        }
        internal static long Num(IDictionary<string,object> obj,string key){
            long v;return long.TryParse(Str(obj,key),NumberStyles.Integer,CultureInfo.InvariantCulture,out v)?Math.Max(0,v):0;
        }
        internal static IDictionary<string,object> Sub(IDictionary<string,object> obj,string key) {
            object value; return obj!=null&&obj.TryGetValue(key,out value)?value as IDictionary<string,object>:null;
        }
        internal static IDictionary<string,object> Json(string line) {
            var js=new JavaScriptSerializer { MaxJsonLength=131072, RecursionLimit=20 };
            return js.DeserializeObject(line) as IDictionary<string,object>;
        }
        internal static string LocalRoute(string json) {
            if(String.IsNullOrWhiteSpace(json) || json.Length>8192)return "";
            try {
                string trimmed=json.Trim();
                string route;
                if(trimmed.StartsWith("/",StringComparison.Ordinal))route=trimmed;
                else{
                    var parser=new JavaScriptSerializer {MaxJsonLength=8192,RecursionLimit=8};
                    object value=parser.DeserializeObject(trimmed);
                    route=value as string??Str(value as IDictionary<string,object>,"route");
                }
                var m=Regex.Match(route,@"^/(?:codex/)?local/([0-9a-fA-F-]{36})/?(?:[?#].*)?$",RegexOptions.CultureInvariant);
                Guid id;return m.Success && Guid.TryParseExact(m.Groups[1].Value,"D",out id)?id.ToString("D"):"";
            }catch {return "";}
        }
    }

    internal sealed class Usage {
        internal Bill Bill;
        internal string Id="",Turn="",Status="";
        internal long Total,Input,Output,Cache,Reasoning,TurnTotal,TurnOutput,LastContext,MaxContext;
        internal bool Running, Breakdown,HasSample,Local,HasTurn;
        internal DateTime LastAt;
        internal double LastRate,MeasuredSeconds;
        internal long MeasuredOutput;
        internal double? Average {get{return MeasuredSeconds>0?(double?)(MeasuredOutput/MeasuredSeconds):null;}}
        internal string ContextText {
            get {
                string last=LastContext>0?Texts.Number(LastContext):"—";
                return MaxContext>0?last+" / "+Texts.Number(MaxContext):last;
            }
        }
        internal Usage Copy(){return (Usage)MemberwiseClone();}
        internal double? Speed(DateTime now) {
            if(!Local)return null;
            if(!Running)return 0;
            if(!HasSample || (now-LastAt).TotalSeconds>60)return null;
            return LastRate;
        }
        internal string DebugView(){
            return String.Format(CultureInfo.InvariantCulture,"local={0} id={1} total={2} input={3} output={4} cached={5} turn={6} running={7} rate={8} lastRate={9:0.0} at={10:HH:mm:ss} state={11} average={12:0.00} measuredOut={13} seconds={14:0.0}",
                Local,Id.Length>=8?Id.Substring(0,8):"-", Total, Input, Output,Cache,TurnTotal,Running,
                Speed(DateTime.UtcNow).HasValue?Speed(DateTime.UtcNow).Value.ToString("0.0",CultureInfo.InvariantCulture):"-",LastRate,LastAt,Status,Average,MeasuredOutput,MeasuredSeconds);
        }
    }

    internal sealed class Meter {
        internal readonly ChargeLedger Ledger=new ChargeLedger();
        internal Action<UsagePoint> OnUsage {get;set;}
        string currentModel="",currentTier="";
        struct Sample { internal long Output; internal double Seconds; internal DateTime End; }
        readonly Queue<Sample> recent=new Queue<Sample>();
        internal Usage Data=new Usage();
        DateTime boundary=DateTime.MinValue;
        long baseTotal=-1,baseOutput=-1;
        bool ended;
        internal Meter(string id){Data.Id=id;Data.Local=true;}
        internal void Start(DateTime at,string turn) {
            Ledger.StartTurn();
            Data.Running=true;Data.HasSample=false;Data.LastRate=0;recent.Clear();
            baseTotal=Data.Total;baseOutput=Data.Output;
            Data.Turn=turn;Data.TurnTotal=Data.TurnOutput=0;Data.HasTurn=true;
            boundary=at;ended=false;
        }
        internal void Stop(){Data.Running=false;ended=true;boundary=DateTime.MinValue;}
        void AddSample(DateTime at,long delta,double seconds) {
            if(delta<=0||seconds<=0)return;
            Data.MeasuredOutput+=delta;Data.MeasuredSeconds+=seconds;
            if(seconds<0.08||seconds>3600)return;
            recent.Enqueue(new Sample{Output=delta,Seconds=seconds,End=at});
            while(recent.Count>1 && (recent.Count>4 || (at-recent.Peek().End).TotalSeconds>20))recent.Dequeue();
            double elapsed=0;long tokens=0;
            foreach(Sample s in recent){elapsed+=s.Seconds;tokens+=s.Output;}
            Data.LastRate=tokens/elapsed;Data.HasSample=true;
        }
        internal void Count(DateTime at, IDictionary<string,object> totals,IDictionary<string,object> last,
                IDictionary<string,object> turn,string turnId,bool detailed,string model="",string tier="") {
            if(totals==null)return;
            long input=Wire.Num(totals,"input_tokens"),output=Wire.Num(totals,"output_tokens");
            long total=Wire.Num(totals,"total_tokens");
            if(total==0) total=input+output;
            if(total<=0)return;
            if(turnId!="" && Data.Turn!="" && turnId!=Data.Turn) {
                Start(DateTime.MinValue,turnId);
                baseTotal=-1; baseOutput=-1;
            }
            if(turnId!="")Data.Turn=turnId;
            if(total<Data.Total || (at<Data.LastAt && Data.LastAt!=DateTime.MinValue))return;
            long delta=output-Data.Output;
            if(Data.Total==0 && last!=null)delta=Wire.Num(last,"output_tokens");
            if(total==Data.Total && output==Data.Output) {
                // This build emits token_usage_record, then the matching token_count after tools.
                // The second timestamp is a generation boundary, never another charge.
                if(!ended && !detailed && at>boundary)boundary=at;
                return;
            }
            if(total>Data.Total){
                var charge=Charge.From(model==""?currentModel:model,tier==""?currentTier:tier,last,total-Data.Total);
                Ledger.Add(charge);
                if(OnUsage!=null)OnUsage(UsagePoint.From(at,boundary,ended,delta,Data,totals,charge,total,input,output));
            }
            if(boundary!=DateTime.MinValue && at>boundary && !ended) AddSample(at,delta,(at-boundary).TotalSeconds);
            if(!ended)Data.Running=true;
            Data.Total=total; Data.Input=input; Data.Output=output;
            Data.Cache=Wire.Num(totals,"cached_input_tokens");Data.Reasoning=Wire.Num(totals,"reasoning_output_tokens");
            Data.Breakdown=(input+output)>0;Data.LastAt=at;
            if(turn!=null) {
                Data.TurnTotal=Wire.Num(turn,"total_tokens");Data.TurnOutput=Wire.Num(turn,"output_tokens");
                Data.HasTurn=true;
            } else if(baseTotal>=0) {
                Data.TurnTotal=Math.Max(0,total-baseTotal);Data.TurnOutput=Math.Max(0,output-baseOutput);Data.HasTurn=true;
            }
            if(last!=null)Data.LastContext=Wire.Num(last,"total_tokens");
            boundary=at;
        }
        internal void Read(string line){
            var obj=Wire.Json(line);
            string type=Wire.Str(obj,"type");
            var pl=Wire.Sub(obj,"payload");
            DateTime at;
            if(!DateTime.TryParse(Wire.Str(obj,"timestamp"),CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out at))return;
            string source=Wire.Str(pl,"thread_id");
            if(source!=""&&!String.Equals(source,Data.Id,StringComparison.OrdinalIgnoreCase))return;
            if(type=="turn_context"){
                currentModel=PriceBook.Model(Wire.Str(pl,"model"));
                currentTier=PriceBook.Tier(Wire.Str(pl,"service_tier"));
            }else if(type=="token_usage_record") {
                var usage=Wire.Sub(pl,"usage");
                string model=PriceBook.Model(Wire.Str(pl,"model"));
                string tier=Wire.Str(pl,"service_tier");
                if(tier=="")tier=Wire.Str(usage,"service_tier");
                Count(at,Wire.Sub(pl,"thread_token_usage"),usage,Wire.Sub(pl,"turn_token_usage"),Wire.Str(pl,"turn_id"),true,model,tier);
            } else if(type=="event_msg") {
                string kind=Wire.Str(pl,"type");
                if(kind=="task_started"||kind=="turn_started"){
                    currentModel=PriceBook.Model(Wire.Str(pl,"model"));currentTier=PriceBook.Tier(Wire.Str(pl,"service_tier"));
                    Start(at,Wire.Str(pl,"turn_id"));long n=Wire.Num(pl,"model_context_window");if(n>0)Data.MaxContext=n;
                }else if(kind=="task_complete"||kind=="turn_aborted"||kind=="turn_complete"||kind=="turn_failed") {
                    string id=Wire.Str(pl,"turn_id");if(id==""||Data.Turn==""||id==Data.Turn)Stop();
                }else if(kind=="token_count"){
                    var info=Wire.Sub(pl,"info");
                    long context=Wire.Num(info,"model_context_window");if(context>0)Data.MaxContext=context;
                    Count(at,Wire.Sub(info,"total_token_usage"),Wire.Sub(info,"last_token_usage"),null,"",false,Wire.Str(info,"model"),Wire.Str(info,"service_tier"));
                }
            }
        }
    }

    internal sealed class Tail {
        const int MaxLine=128*1024;
        internal readonly string PathName; readonly string id;
        internal Meter Meter;
        readonly byte[] chunk=new byte[65536],line=new byte[MaxLine];
        long offset;int size;bool skip,first=true;
        static readonly Regex Header=new Regex(@"^\s*\{\s*""timestamp""\s*:\s*""[^""]+""\s*,\s*(?:""ordinal""\s*:\s*\d+\s*,\s*)?""type""\s*:\s*""(?:turn_context""|token_usage_record""|event_msg""\s*,\s*""payload""\s*:\s*\{\s*""type""\s*:\s*""(?:task_started|turn_started|task_complete|turn_complete|turn_aborted|turn_failed|token_count)"")",RegexOptions.CultureInvariant|RegexOptions.Compiled);
        internal Tail(string path,string thread){id=thread;PathName=path;Meter=new Meter(id);}
        void Reset(long pos) {offset=pos;skip=pos!=0;size=0;Meter=new Meter(id);}
        void Flush() {
            if(!skip && size>1){
                string head=Encoding.UTF8.GetString(line,0,Math.Min(size,340));
                if(Header.IsMatch(head)){
                    try { Meter.Read(size<=340?head:Encoding.UTF8.GetString(line,0,size)); }
                    catch(ArgumentException){}catch(InvalidOperationException){}catch(FormatException){}catch(OverflowException){}
                }
            }
            skip=false;size=0;
        }
        internal void Feed(byte[] data,int length) {
            int cursor=0;
            while(cursor<length){
                int nl=Array.IndexOf<byte>(data,(byte)10,cursor,length-cursor);
                int stop=nl<0?length:nl, n=stop-cursor;
                if(!skip && n>0) {
                    if(size+n>MaxLine)skip=true;
                    else {
                        Buffer.BlockCopy(data,cursor,line,size,n);size+=n;
                        if(size>=340 && !Header.IsMatch(Encoding.UTF8.GetString(line,0,340)))skip=true;
                    }
                }
                if(nl>=0)Flush();
                cursor=stop+1;
            }
        }
        void ReadTo(FileStream input,long limit) {
            input.Seek(offset,SeekOrigin.Begin);
            while(offset<limit) {
                int n=input.Read(chunk,0,(int)Math.Min(chunk.Length,limit-offset));if(n==0)break;
                Feed(chunk,n);offset+=n;
            }
        }
        internal void Update() {
            using(var f=new FileStream(PathName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,65536,FileOptions.SequentialScan)){
                long length=f.Length;
                // The conversation mean must cover every timed generation, including older turns.
                // This scan runs off the display thread. Subsequent reads are append-only.
                if(first||length<offset) {Reset(0);first=false;}
                if(length>offset) {
                    ReadTo(f,length);
                    Array.Clear(chunk,0,chunk.Length);
                    if(size<line.Length)Array.Clear(line,size,line.Length-size);
                }
            }
        }
    }

    internal sealed class Source : IDisposable {
        readonly string home; LocalDb ui,state,history;
        readonly Dictionary<string,Tail> tails=new Dictionary<string,Tail>(StringComparer.OrdinalIgnoreCase);
        readonly LinkedList<string> lru=new LinkedList<string>();
        DateTime retry=DateTime.MinValue;
        internal Source(string path){home=Path.GetFullPath(path);}
        internal static string DefaultHome {
            get {string h=Environment.GetEnvironmentVariable("CODEX_HOME");
                return String.IsNullOrWhiteSpace(h)?Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex"):h;}
        }
        static void Close(ref LocalDb d){if(d!=null)d.Dispose();d=null;}
        public void Dispose(){Close(ref ui);Close(ref state);Close(ref history);}
        internal string Versioned(string stem) {
            int best=-1;string path=null;
            foreach(string f in Directory.GetFiles(home,stem+"_*.sqlite")){
                int v;if(Int32.TryParse(Path.GetFileNameWithoutExtension(f).Substring(stem.Length+1),out v)&&v>best){path=f;best=v;}
            }
            return path;
        }
        string lastRouteJson,routeId="";
        internal string ReadRoute(){
            if(ui==null)ui=new LocalDb(Path.Combine(home,".codex-global-state.sqlite"),3);
            string[] row=ui.Get("SELECT value FROM settings WHERE key='desktop-last-route-v1' LIMIT 1",null);
            if(row==null)return "";
            if(lastRouteJson!=row[0]){lastRouteJson=row[0];routeId=Wire.LocalRoute(row[0]);}
            return routeId;
        }
        internal long Peek(string id){
            if(state==null)state=new LocalDb(Versioned("state"),4);
            string[] row=state.Get("SELECT tokens_used FROM threads WHERE id=? LIMIT 1",id);
            long n;return row!=null&&long.TryParse(row[0],out n)?n:0;
        }
        Tail ForThread(string path,string id) {
            if(path=="")return null;
            Tail tail;
            if(!tails.TryGetValue(id,out tail)||!String.Equals(tail.PathName,path,StringComparison.OrdinalIgnoreCase))
                tails[id]=tail=new Tail(path,id);
            lru.Remove(id);lru.AddFirst(id);
            if(lru.Count>6){tails.Remove(lru.Last.Value);lru.RemoveLast();}
            return tail;
        }
        internal string SafePath(string path,string id) {
            if(String.IsNullOrEmpty(path))return "";
            if(path.StartsWith(@"\\?\",StringComparison.Ordinal))path=path.Substring(4);
            if(path.StartsWith(@"\\",StringComparison.Ordinal)||!Path.IsPathRooted(path))return "";
            path=Path.GetFullPath(path);
            bool local=path.StartsWith(Path.Combine(home,"sessions")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)
                    || path.StartsWith(Path.Combine(home,"archived_sessions")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
            return local && Path.GetFileName(path).EndsWith("-"+id+".jsonl",StringComparison.OrdinalIgnoreCase)?path:"";
        }
        internal Usage Poll(PriceBook prices=null,string fallbackTier="standard") {
            try {
                string id=ReadRoute();
                if(id=="")return new Usage{Status="route"};
                if(state==null)state=new LocalDb(Versioned("state"));
                string[] row=state.Get("SELECT rollout_path,tokens_used FROM threads WHERE id=? LIMIT 1",id);
                if(row==null)return new Usage{Id=id,Local=true,Status="pending"};
                long dbTotal;Int64.TryParse(row[1],out dbTotal);
                string path=SafePath(row[0],id);
                Tail tail=ForThread(path,id);
                var result=new Usage{Id=id,Local=true};
                if(tail!=null) {
                    try {
                        tail.Update();result=tail.Meter.Data.Copy();
                        result.Bill=tail.Meter.Ledger.Calculate(prices,fallbackTier);
                    }catch(IOException){}catch(UnauthorizedAccessException){}
                }
                if(dbTotal>result.Total) {result.Total=dbTotal;result.Breakdown=false;}
                result.Status=result.Breakdown?"usage":"state";
                if(history!=null || DateTime.UtcNow>=retry) {
                    try {
                        if(history==null)history=new LocalDb(Versioned("thread_history"));
                        string[] turn=history.Get("SELECT status,turn_id FROM thread_turns WHERE thread_id=? ORDER BY started_at DESC,rollout_ordinal DESC LIMIT 1",id);
                        if(turn!=null){
                            bool running=String.Equals(turn[0],"inProgress",StringComparison.OrdinalIgnoreCase) || turn[0]=="running";
                            result.Running=running;
                            if(running && result.Turn!="" && turn[1]!=result.Turn){
                                result.HasSample=false;result.TurnTotal=0;result.TurnOutput=0;result.HasTurn=true;
                                result.Bill.StartTurn();
                            }
                        }
                    }catch(IOException){Close(ref history);retry=DateTime.UtcNow.AddSeconds(15);}
                }
                if(ReadRoute()!=id)return new Usage{Status="switch"};
                return result;
            }catch(Exception ex){
                Dispose();return new Usage{Status="read-"+ex.GetType().Name};
            }
        }
    }
}
