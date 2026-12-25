using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace CodexTokenMeter {
    // Same accepted increments as the on-screen meter, partitioned using UTC+8
    // on every PC. Neither the native request ID nor the local path is sent.
    internal struct UsagePoint {
        internal DateTime At;
        internal long Input,Output,Cached,Reasoning,Timed,Milliseconds;
        internal Charge Charge;
        internal static UsagePoint From(DateTime at,DateTime boundary,bool ended,long delta,Usage before,
            IDictionary<string,object> totals,Charge charge,long total,long input,long output){
            long growth=total-before.Total;
            long outgoing=Math.Min(growth,Math.Max(0,output-before.Output));
            long incoming=growth-outgoing;
            long cached=Math.Min(incoming,Math.Max(0,Wire.Num(totals,"cached_input_tokens")-before.Cache));
            long reasoning=Math.Min(outgoing,Math.Max(0,Wire.Num(totals,"reasoning_output_tokens")-before.Reasoning));
            bool timed=!ended&&delta>0&&boundary!=DateTime.MinValue&&at>boundary;
            long ms=timed?Math.Max(1,(long)Math.Round((at-boundary).TotalMilliseconds)):0;
            return new UsagePoint{At=at,Input=incoming,Output=outgoing,Cached=cached,Reasoning=reasoning,
                Timed=ms>0?Math.Min(outgoing,delta):0,Milliseconds=outgoing>0?ms:0,Charge=charge};
        }
    }
    internal sealed class UsageGroup {
        public string day,model,tier;
        public long input,output,cached,reasoning,calls,timed,ms,priced,assumed,@long;
        public decimal usd;
    }
    internal sealed class SyncMetrics {
        static readonly Regex Known=new Regex(@"^(?:gpt-[a-z0-9.-]{1,72}|o[1-9][a-z0-9_.-]{0,64}|codex-[a-z0-9.-]{1,64})$",RegexOptions.CultureInvariant);
        readonly List<UsagePoint> points=new List<UsagePoint>();
        internal void Add(UsagePoint item){points.Add(item);}
        internal int Calls{get{return points.Count;}}
        internal long Total{get;private set;}
        internal static long Epoch(DateTime t){return (t.ToUniversalTime().Ticks-621355968000000000L)/TimeSpan.TicksPerMillisecond;}
        internal object Snapshot(PriceBook prices,FxRate yuan,string fallback) {
            var rows=new SortedDictionary<string,UsageGroup>(StringComparer.Ordinal);
            long latest=0;Total=0;
            foreach(var p in points){
                var charge=p.Charge;
                string tier=charge.Tier==""?fallback:charge.Tier;
                string model=Known.IsMatch(charge.Model??"")?charge.Model:"unknown";
                string date=p.At.ToUniversalTime().AddHours(8).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
                string key=date+"|"+model+"|"+tier;
                UsageGroup g;
                if(!rows.TryGetValue(key,out g)){
                    g=new UsageGroup{day=date,model=model,tier=tier};
                    rows.Add(key,g);
                }
                latest=Math.Max(latest,Epoch(p.At));
                g.input+=p.Input;g.output+=p.Output;g.cached+=p.Cached;g.reasoning+=p.Reasoning;
                g.timed+=p.Timed;g.ms+=p.Milliseconds;g.calls++;Total+=p.Input+p.Output;
                if(charge.Tier=="")g.assumed++;
                if(charge.Valid&&charge.Input>prices.Boundary)g.@long++;
                var b=new Bill();b.Apply(charge,prices,fallback);
                g.priced+=b.Covered;g.usd+=b.TotalUsd;
            }
            return new {latest=latest,tokens=Total,calls=points.Count,cny=yuan.Rate,fxDate=yuan.Date,
                pricesDate=prices.Date,rows=new List<UsageGroup>(rows.Values)};
        }
    }
}
