using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using CodexTokenMeter;

// No API calls, account or live exchange rates are required for the tests.
class BillingTest {
    static int checks,errors;
    static void Check(bool ok,string label){checks++;if(!ok){errors++;Console.WriteLine("FAIL "+label);}}
    static Charge Request(long input,long output,long cached=0,string tier="",string name="gpt-6.3-astra"){
        return new Charge{Valid=true,Input=input,Output=output,Cached=cached,Tier=tier,Model=name};
    }
    static string Usage(string text,string kind="event_msg"){
        return "{\"timestamp\":\"2026-01-01T01:00:00Z\",\"type\":\""+kind+"\",\"payload\":"+text+"}";
    }
    static string Page() {
        var s=new StringBuilder("Prices per 1M tokens.\nRates apply up to 272,000 input tokens, including cached input.\n");
        foreach(string tier in new[]{"Standard","Fast","Ultrafast"}){
            s.AppendLine(tier).AppendLine("### "+tier+" pricing data");
            s.AppendLine("| Model | Short context input | Short context output | Short context cached input | Short context 30m write | Short context 12h write | Long context input | Long context output | Long context cached input | Long context 30m write | Long context 12h write |");
            s.AppendLine("| gpt-example | $3 | $4 | $0.1 | $5 | $6 | $7 | $8 | $0.2 | $9 | $10 |");
            s.AppendLine("| Model | Input | Output | Cached input |");
            for(int i=0;i<11;i++)s.AppendLine("| gpt-test-"+i+" | $0.125 | $1 | $0.01 |");
        }
        s.AppendLine("Standard").AppendLine("### Grouped Pricing Table data");
        s.AppendLine("| Category | Model | Input | Output | Cached input | 30m write | 12h write |");
        s.AppendLine("| Codex | gpt-codex-test | $2 | $3 | $0.15 | - | - |");
        return s.ToString();
    }
    static void TestPricing(PriceBook book){
        Check(book.Count>=90&&book.Boundary==272000,"bundled tiers and boundary");
        Check(PriceBook.Tier("priority")=="fast"&&PriceBook.Tier("default")=="standard","service aliases");
        Check(book.Find("gpt-6.3-astra-2026-11-30","standard",100).Input==8m,"dated snapshot");
        Check(book.Find("gpt-6.3-astra","ultrafast",100)==null,"no invented tier");
        Check(book.Find("gpt-5.3-codex","fast",100).Cached==.35m,"Codex-specific table");
        Check(book.Find("gpt-5.4-mini","standard",500000).Input==.75m,"flat price");
        Check(PriceBook.Decode(book.Encode()).Encode()==book.Encode(),"snapshot round trip");
        var demo=PriceBook.FromOfficial(Page(),DateTime.UtcNow);
        Check(demo.Find("gpt-example","standard",272000).Write12==6m&&demo.Find("gpt-example","fast",272001).Write30==9m,"matrix parse");
        Check(demo.Find("gpt-test-0","standard",500000).Input==.125m,"fractional price parse");
        Check(demo.Find("gpt-codex-test","standard",50).Cached==.15m&&!demo.Covers(book),"specialized rows and truncated data protection");
        foreach(string page in new[]{"","<html>offline</html>",Page().Replace("272,000","N/A"),Page().Replace("$3","$-3"),Page().Replace("1M","1k")}){
            bool rejected=false;
            try{PriceBook.FromOfficial(page,DateTime.UtcNow);}catch(InvalidDataException){rejected=true;}
            Check(rejected,"bad public pricing rejected");
        }
        var edge=new Bill();
        edge.Apply(Request(272000,200),book,"standard");
        Check(edge.TotalUsd==2.184m&&edge.LongCalls==0,"272000 inclusive short, exclude output from threshold");
        edge.Apply(Request(272001,200,272000),book,"standard");
        Check(edge.LastUsd==.229616m && edge.LongCalls==1,"all tokens in a long request including reads");
        var shortCalls=new Bill();
        shortCalls.Apply(Request(200000,1),book,"standard");
        shortCalls.Apply(Request(200000,1),book,"standard");
        Check(shortCalls.TotalUsd==3.20008m&&shortCalls.LongCalls==0,"session total never sets long context");
        string raw="{\"input_tokens\":12000,\"output_tokens\":500,\"reasoning_output_tokens\":100,\"input_tokens_details\":{\"cached_tokens\":4000,\"cache_write_tokens\":7000,\"cache_write_tokens_details\":{\"ttl_30m_tokens\":3000,\"ttl_12h_tokens\":4000}}}";
        var charge=Charge.From("gpt-6.3-astra","default",Wire.Json(raw),12500);
        var b=new Bill();b.Apply(charge,book,"fast");
        Check(charge.Valid&&charge.Ordinary==1000&&charge.Write30==3000&&charge.Write12==4000,"input is partitioned once");
        Check(b.OrdinaryUsd==.008m&&b.CachedUsd==.0016m&&b.WriteUsd==.11m&&b.OutputUsd==.02m,"read and write rates");
        Check(b.TotalUsd==.1396m&&!b.AssumedTier&&b.Tier=="standard"&&!b.AssumedRetention,"explicit service tier beats fallback");
        var simple=Charge.From("gpt-6.3-astra","priority",Wire.Json("{\"input_tokens\":1000,\"cached_input_tokens\":600,\"cache_write_input_tokens\":400,\"output_tokens\":10}"),1010);
        b.Apply(simple,book,"standard");
        Check(simple.Write30==400&&simple.AssumedRetention&&b.LastUsd==.00928m&&b.MultipleTiers,"priority and default write lifetime");
        foreach(string broken in new[]{raw.Replace(":12000",":9000"),raw.Replace(":3000",":2999"),raw.Replace(":500",":-1"),"{}"}){
            Check(!Charge.From("gpt-6.3-astra","standard",Wire.Json(broken),12500).Valid,"invalid quantities rejected");
        }
        var u=new Usage{Local=true,Total=1000};
        u.Bill.Apply(Request(900,100,0,"","unknown"),book,"standard");
        Check(!u.Bill.HasCost&&CostDisplay.Amount(u,FxRate.USD)=="—","unpriced is not zero");
        u.Bill.Apply(Request(100,100),book,"standard");u.Total+=200;
        Check(u.Bill.Partial(u.Total)&&CostDisplay.Amount(u,FxRate.USD).EndsWith("*"),"partial usage explicitly marked");
        var ledger=new ChargeLedger();
        ledger.Add(Request(100000,100,0,"","gpt-6.2-sol"));
        ledger.StartTurn();
        ledger.Add(Request(200000,500,0,"fast"));
        Bill v=ledger.Calculate(book,"standard");
        Check(v.TurnUsd==3.24m&&v.TotalUsd==3.441m&&v.MultipleModels&&v.AssumedTier,"mixed models and turns");
        Check(ledger.Calculate(book,"standard").TotalUsd==v.TotalUsd,"poll idempotence");
        Check(ledger.Calculate(book,"fast").TotalUsd==3.642m,"change only unreported tiers");
        ledger.StartTurn();
        Check(ledger.Calculate(book,"standard").TurnUsd==0&&ledger.Calculate(book,"standard").TotalUsd==3.441m,"new turn without samples");
        ledger.Add(Request(250,1));
        Check(ledger.Calculate(book,"standard").TurnUsd==.00204m,"incremental charge");
        var meter=new Meter("id");
        meter.Read(Usage("{\"type\":\"task_started\",\"turn_id\":\"a\"}"));
        meter.Read(Usage("{\"model\":\"gpt-6.3-astra\",\"service_tier\":\"priority\"}","turn_context"));
        string amt="{\"input_tokens\":200,\"output_tokens\":3,\"cached_input_tokens\":100,\"total_tokens\":203}";
        string legacy=Usage("{\"type\":\"token_count\",\"info\":{\"last_token_usage\":"+amt+",\"total_token_usage\":"+amt+"}}");
        meter.Read(legacy);meter.Read(legacy);
        Check(meter.Ledger.Calculate(book,"standard").TotalUsd==.00192m,"legacy metadata, no duplicate");
        meter.Read(Usage("{\"type\":\"task_started\",\"turn_id\":\"b\"}"));
        meter.Read(Usage("{\"turn_id\":\"b\",\"model\":\"gpt-6.3-astra\",\"service_tier\":\"default\",\"thread_token_usage\":{\"input_tokens\":400,\"output_tokens\":6,\"total_tokens\":406},\"usage\":"+amt+"}","token_usage_record"));
        meter.Read(legacy);
        Check(meter.Ledger.Calculate(book,"fast").TotalUsd==.00288m,"new record tier and obsolete duplicate");
    }
    static void TestFx(ExchangeBook rates){
        Check(rates.Count==Currency.All.Length,"all bundled currencies");
        foreach(Currency c in Currency.All){
            var fx=rates.Get(c.Code);
            Check(fx.Code==c.Code&&fx.Rate>0&&fx.Format(1m).StartsWith(c.Symbol),"FX "+c.Code);
            Check(fx.Format(.00000001m)!=""&&fx.Format(.00001m)!=fx.Format(0m),"no zero rounding "+c.Code);
        }
        Check(rates.Get("UNKNOWN")==FxRate.USD,"unsupported currencies never relabel a dollar");
        Check(Currency.Automatic(false,"CNY")=="CNY"&&Currency.Automatic(false,"USD")=="CNY","Chinese default");
        Check(Currency.Automatic(false,"HKD")=="HKD"&&Currency.Automatic(false,"TWD")=="TWD","regional Chinese currencies");
        Check(Currency.Automatic(true,"GBP")=="GBP"&&Currency.Automatic(true,"CNY")=="USD","English region mapping");
        string snapshot=rates.Encode();
        Check(ExchangeBook.Decode(snapshot).Get("CNY").Rate==rates.Get("CNY").Rate,"round trip");
        foreach(string s in new[]{"[]",snapshot.Replace("\"USD\"","\"EUR\""),snapshot.Replace("\"CNY\"","\"USD\"")}){
            bool rejected=false;
            try{ExchangeBook.Decode(s);}catch(InvalidDataException){rejected=true;}
            Check(rejected,"incomplete FX rejected");
        }
    }
    static void MainTest(){
        var snapshot=new PriceSync(null);
        TestPricing(snapshot.Prices);TestFx(snapshot.Exchange);
        string dir=Path.Combine(Path.GetTempPath(),"meter-rates-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try{
            var state=new PriceSync(dir);
            var p=state.Prices;decimal before=state.Exchange.Get("CNY").Rate;
            using(var done=new ManualResetEvent(false)){
                state.Refresh(true,a=>a(),()=>done.Set(),url=>"unavailable");
                Check(done.WaitOne(5000)&&state.PriceOffline&&state.FxOffline&&state.Prices==p&&state.Exchange.Get("CNY").Rate==before,"offline keeps prices");
                done.Reset();
                state.Refresh(true,a=>a(),()=>done.Set(),url=>url==ExchangeBook.Url?snapshot.Exchange.Encode():"truncated HTML");
                Check(done.WaitOne(5000)&&state.PriceOffline&&!state.FxOffline&&state.Prices==p,"independent FX update");
            }
            File.WriteAllText(Path.Combine(dir,"openai-prices.txt"),p.Encode());
            var loaded=new PriceSync(dir);
            Check(loaded.Checked&&loaded.NextCheck>DateTime.UtcNow,"daily cache");
            loaded.Refresh(false,a=>a(),delegate{},url=>{throw new Exception("unexpected fetch");});
            Check(!loaded.Busy,"no redundant fetch");
            File.WriteAllText(Path.Combine(dir,"openai-prices.txt"),"invalid");
            Check(new PriceSync(dir).Prices.Count==snapshot.Prices.Count,"invalid cache falls back");
            var pref=new BillingSettings(dir,"CNY",null){PreferredTier="fast",PreferredCurrency="JPY",Online=false,Show=false};
            Check(pref.Save(),"save");
            var reopened=new BillingSettings(dir,"CNY",null);
            Check(!reopened.Online&&!reopened.Show&&reopened.Unit(UiText.Chinese)=="JPY"&&reopened.Unit(UiText.English)=="JPY"&&reopened.FallbackTier=="fast","persisted currency independent of language");
            string config=Path.Combine(dir,"sample.toml");
            File.WriteAllText(config,"service_tier = 'priority' # inline\n[profile]\nservice_tier='default'\n");
            Check(BillingSettings.ReadTier(config)=="fast","read top-level tier");
            File.WriteAllText(config,"[profile]\nservice_tier='priority'\n");
            Check(BillingSettings.ReadTier(config)=="standard","ignore nested tier");
        }finally{
            foreach(string file in new[]{"openai-prices.txt","exchange-rates.json","billing.txt","sample.toml"}){
                string path=Path.Combine(dir,file);if(File.Exists(path))File.Delete(path);
            }
            if(Directory.GetFileSystemEntries(dir).Length==0)Directory.Delete(dir);
        }
    }
    static int Main(){
        Thread.CurrentThread.CurrentCulture=new CultureInfo("de-DE");
        MainTest();
        Console.WriteLine("Billing and FX tests: "+(checks-errors)+"/"+checks);return errors==0?0:1;
    }
}
