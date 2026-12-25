using System;
using System.Collections.Generic;
using System.Globalization;

namespace CodexTokenMeter {
    // One reported inference request. Never apply long-context rates to the
    // cumulative session counter or add reasoning to output a second time.
    internal struct Charge {
        internal string Model,Tier;
        internal long Input,Cached,Write30,Write12,Output;
        internal bool AssumedRetention,Valid;
        internal long Ordinary {get{return Input-Cached-Write30-Write12;}}
        internal long Tokens {get{return Input+Output;}}
        static long Read(IDictionary<string,object> source,string key,long fallback) {
            if(source==null||!source.ContainsKey(key))return fallback;
            long n;
            return Int64.TryParse(Wire.Str(source,key),NumberStyles.None,CultureInfo.InvariantCulture,out n)&&n>=0&&n<=1000000000000L?n:-1;
        }
        internal static Charge From(string model,string tier,IDictionary<string,object> usage,long available){
            var c=new Charge{Model=PriceBook.Model(model),Tier=PriceBook.Tier(tier)};
            if(usage==null)return c;
            var detail=Wire.Sub(usage,"input_tokens_details");
            c.Input=Read(usage,"input_tokens",-1);
            c.Output=Read(usage,"output_tokens",-1);
            c.Cached=Read(usage,"cached_input_tokens",Read(detail,"cached_tokens",0));
            var split=Wire.Sub(detail,"cache_write_tokens_details")??Wire.Sub(usage,"cache_write_tokens_details");
            c.Write30=Read(split,"ttl_30m_tokens",0);
            c.Write12=Read(split,"ttl_12h_tokens",0);
            long writes=Read(usage,"cache_write_input_tokens",Read(detail,"cache_write_tokens",c.Write30+c.Write12));
            if(writes>0&&split==null){
                string ttl=Wire.Str(usage,"cache_write_ttl");
                if(ttl=="12h")c.Write12=writes;
                else if(ttl=="30m"||ttl==""){c.Write30=writes;c.AssumedRetention=ttl=="";}
                else return c;
            }
            c.Valid=c.Input>=0&&c.Output>=0&&c.Cached>=0&&c.Write30>=0&&c.Write12>=0
                && c.Ordinary>=0 && c.Write30+c.Write12==writes && c.Tokens>0 && c.Tokens<=available
                && Read(usage,"total_tokens",c.Tokens)==c.Tokens;
            return c;
        }
    }

    // Immutable to the UI once copied from the reader. USD is never rounded
    // before display or currency conversion.
    internal struct Bill {
        internal decimal OrdinaryUsd,CachedUsd,WriteUsd,OutputUsd,TurnUsd,LastUsd;
        internal long Covered,TurnCovered;
        internal int Priced,Skipped,LongCalls;
        internal string Model,Tier,LastModel,LastTier;
        internal bool AssumedTier,AssumedRetention,LastPriced,MultipleModels,MultipleTiers;
        internal decimal TotalUsd {get{return OrdinaryUsd+CachedUsd+WriteUsd+OutputUsd;}}
        internal bool HasCost {get{return Priced>0;}}
        internal bool Partial(long reported){return Skipped>0||Covered!=reported;}
        internal void StartTurn(){TurnUsd=0;TurnCovered=0;}
        internal void Apply(Charge request,PriceBook prices,string fallback){
            string tier=request.Tier==""?fallback:request.Tier;
            if(request.Tier=="")AssumedTier=true;
            if(Model==null)Model=request.Model;
            if(Tier==null)Tier=tier;
            if(Model!=request.Model)MultipleModels=true;
            if(Tier!=tier)MultipleTiers=true;
            LastModel=request.Model;LastTier=tier;LastPriced=false;LastUsd=0;
            var rate=request.Valid?prices.Find(request.Model,tier,request.Input):null;
            if(rate==null || !rate.Supports(request)){Skipped++;return;}
            decimal ordinary=request.Ordinary*rate.Input/1000000m;
            decimal cached=request.Cached*rate.Cached/1000000m;
            decimal write=(request.Write30*rate.Write30+request.Write12*rate.Write12)/1000000m;
            decimal output=request.Output*rate.Output/1000000m;
            OrdinaryUsd+=ordinary;CachedUsd+=cached;WriteUsd+=write;OutputUsd+=output;
            LastUsd=ordinary+cached+write+output;TurnUsd+=LastUsd;
            LastPriced=true;Priced++;Covered+=request.Tokens;TurnCovered+=request.Tokens;
            if(request.Input>prices.Boundary)LongCalls++;
            AssumedRetention|=request.AssumedRetention;
        }
    }

    // Store only quantities and model/tier labels in memory. Reprice cached
    // sessions on a rate change without rereading logs or affecting speed samples.
    internal sealed class ChargeLedger {
        readonly List<Charge> calls=new List<Charge>();
        int firstInTurn,position,calculatedTurn=-1;
        PriceBook lastBook;
        string lastTier;
        Bill bill;
        internal void StartTurn(){firstInTurn=calls.Count;}
        internal void Add(Charge charge){calls.Add(charge);}
        internal Bill Calculate(PriceBook prices,string fallback){
            if(prices==null)return new Bill();
            if(lastBook!=prices||lastTier!=fallback){
                lastBook=prices;lastTier=fallback;position=0;calculatedTurn=-1;bill=new Bill();
            }
            if(calculatedTurn!=firstInTurn){
                bill.StartTurn();
                calculatedTurn=firstInTurn;
            }
            while(position<calls.Count) {
                if(position==firstInTurn)bill.StartTurn();
                bill.Apply(calls[position],prices,fallback);
                position++;
            }
            if(firstInTurn==calls.Count)bill.StartTurn();
            return bill;
        }
    }
}
