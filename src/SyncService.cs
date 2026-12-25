using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace CodexTokenMeter {
    internal sealed class SyncTransport {
        readonly SyncAccount account;
        readonly object gate=new object();
        HttpWebRequest active;
        volatile bool cancelled;
        internal SyncTransport(SyncAccount value){account=value;}
        internal void Cancel(){
            cancelled=true;
            lock(gate){if(active!=null)active.Abort();}
        }
        internal IDictionary<string,object> Send(byte[] body){
            if(!account.Valid()||body.Length>2200000)throw new InvalidDataException();
            if((int)ServicePointManager.SecurityProtocol!=0)ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            var target=new Uri(account.origin+"/api/sync");
            if(target.GetLeftPart(UriPartial.Authority)!=account.origin||target.Scheme!="https")throw new InvalidDataException();
            var req=(HttpWebRequest)WebRequest.Create(target);
            req.Method="POST";req.ContentType="application/json";req.Accept="application/json";
            req.AllowAutoRedirect=false;req.UseDefaultCredentials=false;req.PreAuthenticate=false;
            req.Timeout=16000;req.ReadWriteTimeout=16000;req.ContentLength=body.Length;
            req.UserAgent="CodexTokenMeter/"+Program.Release;
            req.Headers["OAI-Sites-Authorization"]="Bearer "+account.service;
            req.Headers["X-Recall-Device"]=account.deviceKey;
            lock(gate){if(cancelled)throw new OperationCanceledException();active=req;}
            try{
                using(var stream=req.GetRequestStream())stream.Write(body,0,body.Length);
                using(var resp=(HttpWebResponse)req.GetResponse()){
                    if(resp.StatusCode!=HttpStatusCode.OK||resp.ContentLength>4096||
                        !resp.ContentType.StartsWith("application/json",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
                    using(var reader=new StreamReader(resp.GetResponseStream(),Encoding.UTF8)){
                        char[] data=new char[4097];int size=reader.ReadBlock(data,0,data.Length);
                        if(size>4096)throw new InvalidDataException();
                        return Wire.Json(new string(data,0,size));
                    }
                }
            }catch(WebException e){
                var resp=e.Response as HttpWebResponse;
                if(resp!=null)using(resp){
                    if(resp.StatusCode==HttpStatusCode.Forbidden||resp.StatusCode==HttpStatusCode.Unauthorized)
                        return new Dictionary<string,object>{{"state","denied"}};
                }
                throw;
            }finally{lock(gate)active=null;Array.Clear(body,0,body.Length);}
        }
    }

    internal sealed class SyncPass {
        sealed class Stamp {
            internal long length,write;
            internal string rate;
            internal bool archived,limited,conflict;
        }
        readonly SyncAccount account;
        readonly HashSet<string> legacy;
        readonly Func<byte[],IDictionary<string,object>> send;
        readonly Dictionary<string,SyncTranscript> cache=new Dictionary<string,SyncTranscript>();
        readonly LinkedList<string> lru=new LinkedList<string>();
        readonly Dictionary<string,Stamp> synced=new Dictionary<string,Stamp>();
        readonly JavaScriptSerializer js=new JavaScriptSerializer{MaxJsonLength=2700000,RecursionLimit=36};
        DateTime helloDue;
        internal int Sent,Warnings,Skipped;
        internal SyncPass(SyncAccount profile,HashSet<string> allow,Func<byte[],IDictionary<string,object>> sender){
            account=profile;legacy=allow;send=sender;
        }
        internal static byte[] Encode(object data){
            return Encoding.UTF8.GetBytes(new JavaScriptSerializer{MaxJsonLength=2700000,RecursionLimit=36}.Serialize(data));
        }
        internal string Hello(){
            var ack=send(Encode(new{v=1,action="hello",version=Program.Release,name=account.name}));
            string result=Wire.Str(ack,"state");
            if(result=="active"){
                if(Wire.Num(ack,"v")!=1||Wire.Str(ack,"code")!=account.Id.Substring(0,10))throw new InvalidDataException();
                helloDue=DateTime.UtcNow.AddMinutes(2);
            }
            return result;
        }
        internal void Forget(){helloDue=DateTime.MinValue;}
        SyncTranscript Read(SyncRow row,FileInfo f,Func<bool> stop){
            SyncTranscript t;
            if(!cache.TryGetValue(row.Id,out t)||row.Path!=t.FileName||f.Length<t.Position||
                (f.Length==t.Position&&t.Stamp!=f.LastWriteTimeUtc.Ticks))
                cache[row.Id]=t=new SyncTranscript(row.Path,row.Id,account.text);
            lru.Remove(row.Id);lru.AddFirst(row.Id);
            if(lru.Count>6){cache.Remove(lru.Last.Value);lru.RemoveLast();}
            t.Read(stop);t.Stamp=f.LastWriteTimeUtc.Ticks;
            return t;
        }
        internal string Run(Func<List<SyncRow>> getRows,PriceBook prices,FxRate yuan,string tier,Func<bool> stop,bool force=false){
            if(stop())return "paused";
            if(force||DateTime.UtcNow>=helloDue){
                var status=Hello();
                if(status!="active")return status;
            }
            var rows=getRows();
            string priceKey=prices.Date+"|"+tier+"|"+yuan.Date+"|"+yuan.Rate.ToString(CultureInfo.InvariantCulture)+"|"+SyncHash.Of(prices.Encode());
            int warnings=0,skipped=0,count=0;
            foreach(var row in rows){
                if(stop())return "paused";
                if(!row.Allowed(account,legacy)){skipped++;continue;}
                var f=new FileInfo(row.Path);
                if(!f.Exists)continue;
                Stamp saved;
                if(!force&&synced.TryGetValue(row.Id,out saved)&&saved.length==f.Length&&saved.write==f.LastWriteTimeUtc.Ticks&&
                    saved.archived==row.Archived&&saved.rate==priceKey){
                    count++;if(saved.limited||saved.conflict)warnings++;
                    continue;
                }
                SyncTranscript item;
                try{item=Read(row,f,stop);}
                catch(IOException){warnings++;continue;}catch(UnauthorizedAccessException){warnings++;continue;}
                if(stop())return "paused";
                if(!item.Verified){warnings++;continue;}
                bool text=account.text&&!item.TextLimited&&(force||item.TextVersion!=item.SentVersion||row.Archived!=item.SentArchived);
                bool updated=force||item.Metrics.Calls!=item.SentCalls||item.Pricing!=priceKey||text||row.Archived!=item.SentArchived;
                var stamp=new Stamp{length=f.Length,write=f.LastWriteTimeUtc.Ticks,archived=row.Archived,rate=priceKey,limited=item.TextLimited};
                if(updated){
                    var visible=text?item.Visible():null;
                    if(visible!=null&&visible.Count==0)visible=null;
                    if(visible!=null&&Encoding.UTF8.GetByteCount(js.Serialize(visible))>1400000){visible=null;stamp.limited=true;}
                    var stats=item.Metrics.Snapshot(prices,yuan,tier);
                    byte[] payload=Encode(new {v=1,action="push",id=row.PublicId,archived=row.Archived,messages=visible,stats=stats});
                    if(stop())return "paused";
                    var ack=send(payload);
                    string state=Wire.Str(ack,"state");
                    if(state!="ok"&&state!="removed"){Forget();return state;}
                    string disposition=Wire.Str(ack,"text");
                    stamp.conflict=disposition=="conflict"||disposition=="older";
                    item.SentVersion=item.TextVersion;item.SentCalls=item.Metrics.Calls;item.SentArchived=row.Archived;
                    item.Pricing=priceKey;
                }else if(synced.TryGetValue(row.Id,out saved)){
                    stamp.conflict=saved.conflict;stamp.limited=saved.limited;
                }
                count++;if(stamp.limited||stamp.conflict)warnings++;
                synced[row.Id]=stamp;
            }
            Sent=count;Warnings=warnings;Skipped=skipped;
            return warnings>0?"warning":skipped>0?"restricted":"ok";
        }
    }

    internal sealed class SyncService : IDisposable {
        readonly AutoResetEvent wake=new AutoResetEvent(false);
        readonly Thread thread;
        readonly SyncTransport http;
        readonly SyncPass pass;
        readonly PriceSync prices;
        readonly BillingSettings billing;
        internal readonly SyncAccount Account;
        volatile bool stopped;
        int force;
        string state="starting";
        long lastSuccess;
        internal string State {get{return Interlocked.CompareExchange(ref state,null,null);}}
        internal DateTime Last {get{return new DateTime(Interlocked.Read(ref lastSuccess),DateTimeKind.Utc);}}
        internal int Sent {get{return pass.Sent;}}
        internal int Warnings {get{return pass.Warnings;}}
        internal int Skipped {get{return pass.Skipped;}}
        internal SyncService(SyncAccount profile,PriceSync source,BillingSettings settings){
            Account=profile;prices=source;billing=settings;
            http=new SyncTransport(profile);pass=new SyncPass(profile,profile.Legacy(),http.Send);
            thread=new Thread(Work){Name="Codex Token Meter private sync",IsBackground=true,Priority=ThreadPriority.BelowNormal};
            thread.Start();
        }
        internal void Request(bool manual=false){
            if(stopped)return;
            if(manual)Interlocked.Exchange(ref force,1);
            try{wake.Set();}catch(ObjectDisposedException){}
        }
        void Work(){
            int failed=0;
            try{
                while(!stopped){
                    int wait=15000;
                    try{
                        bool manual=Interlocked.Exchange(ref force,0)!=0;
                        if(manual)Interlocked.Exchange(ref state,"working");
                        string outcome=pass.Run(()=>SyncRow.Read(Source.DefaultHome),prices.Prices,prices.Exchange.Get("CNY"),billing.FallbackTier,()=>stopped,manual);
                        if(outcome=="ok"||outcome=="restricted"||outcome=="warning"){
                            Interlocked.Exchange(ref lastSuccess,DateTime.UtcNow.Ticks);failed=0;
                        }else{
                            pass.Forget();wait=outcome=="pending"?15000:outcome=="paused"?45000:180000;
                        }
                        Interlocked.Exchange(ref state,outcome);
                        if(outcome=="revoked")return;
                    }catch(Exception){
                        if(stopped)return;
                        pass.Forget();failed=Math.Min(failed+1,5);
                        Interlocked.Exchange(ref state,"retry");wait=Math.Min(300000,10000*(1<<failed));
                    }
                    if(!stopped)wake.WaitOne(wait);
                }
            }finally{wake.Dispose();}
        }
        public void Dispose(){
            if(stopped)return;
            stopped=true;http.Cancel();try{wake.Set();}catch(ObjectDisposedException){}
            thread.Join(500);
        }
    }
}
