using System;
using System.Globalization;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace CodexTokenMeter {
    // All unit prices are in USD per million tokens. A negative field means
    // OpenAI did not publish a price for that component.
    internal sealed class ModelPrice {
        internal readonly decimal Input,Output,Cached,Write30,Write12;
        internal ModelPrice(decimal[] data,int start) {
            Input=data[start]; Output=data[start+1]; Cached=data[start+2];
            Write30=data[start+3];Write12=data[start+4];
        }
        internal bool Supports(Charge c){
            return Input>=0 && Output>=0 && (c.Cached==0||Cached>=0)
                && (c.Write30==0||Write30>=0) && (c.Write12==0||Write12>=0);
        }
    }

    internal sealed class PriceBook {
        internal const string Url="https://developers.openai.com/api/docs/pricing.md";
        const string Matrix="Model|Short context input|Short context output|Short context cached input|Short context 30m write|Short context 12h write|Long context input|Long context output|Long context cached input|Long context 30m write|Long context 12h write";
        const string Flat="Model|Input|Output|Cached input";
        static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
        static readonly Regex Slug=new Regex(@"^[a-z0-9][a-z0-9.\-]{0,74}$",RegexOptions.CultureInvariant);
        static readonly Regex Snapshot=new Regex(@"-\d{4}-\d{2}-\d{2}$",RegexOptions.CultureInvariant);
        readonly SortedDictionary<string,decimal[]> fields=new SortedDictionary<string,decimal[]>(StringComparer.Ordinal);
        readonly Dictionary<string,ModelPrice[]> rates=new Dictionary<string,ModelPrice[]>(StringComparer.Ordinal);
        internal readonly int Boundary;
        internal readonly string Date;
        internal int Count {get{return rates.Count;}}
        PriceBook(string date,int boundary) {
            DateTime d;
            if(!DateTime.TryParseExact(date,"yyyy-MM-dd",Inv,DateTimeStyles.None,out d)||d>DateTime.UtcNow.Date.AddDays(1)
                ||boundary<10000||boundary>10000000)throw new InvalidDataException("Invalid price date or context boundary.");
            Boundary=boundary;Date=date;
        }
        internal static string Tier(string s){
            switch((s??"").Trim().ToLowerInvariant()){
                case "default": case "standard": return "standard";
                case "fast": case "priority":return "fast";
                case "ultrafast":return "ultrafast";
                case "batch":return "batch";
                case "flex":return "flex";
                case "":case "auto":return "";
                default:return "unknown";
            }
        }
        internal static string Model(string s){
            if(String.IsNullOrEmpty(s) || s.Length>100)return "";
            string name=s.Trim().ToLowerInvariant();
            return Slug.IsMatch(name)?name:"";
        }
        internal ModelPrice Find(string model,string tier,long input){
            ModelPrice[] pair;
            string name=Model(model);
            if(!rates.TryGetValue(tier+"|"+name,out pair)){
                string original=Snapshot.Replace(name,"");
                if(name==original||!rates.TryGetValue(tier+"|"+original,out pair))return null;
            }
            return pair[input>Boundary?1:0];
        }
        static decimal Amount(string field,bool usd){
            if(field=="-")return -1m;
            if(usd){
                if(!field.StartsWith("$",StringComparison.Ordinal))throw new InvalidDataException("USD price required.");
                field=field.Substring(1);
            }
            decimal n;
            if(!Decimal.TryParse(field,NumberStyles.AllowDecimalPoint,Inv,out n)||n<0m||n>100000m)
                throw new InvalidDataException("Invalid price.");
            return n;
        }
        void Add(string name,string tier,string[] row,int start,bool usd) {
            int n=row.Length-start;
            if((n!=3&&n!=5&&n!=10)||String.IsNullOrEmpty(Model(name))||Tier(tier)!=tier||tier==""||tier=="unknown")
                throw new InvalidDataException("Invalid model row.");
            decimal[] data=new decimal[n==3?5:n];
            for(int i=0;i<data.Length;i++)data[i]=i<n?Amount(row[start+i],usd):-1m;
            if(data[0]<0||data[1]<0)return;
            string key=tier+"|"+name;
            var shortPrice=new ModelPrice(data,0);var longPrice=n==10?new ModelPrice(data,5):shortPrice;
            if(fields.ContainsKey(key))throw new InvalidDataException("Ambiguous prices.");
            fields[key]=data;
            rates[key]=new[]{shortPrice,longPrice};
        }
        PriceBook Checked(){
            int std=0,fast=0,ultra=0;
            foreach(var kv in rates){
                if(kv.Key.StartsWith("standard|",StringComparison.Ordinal))std++;
                if(kv.Key.StartsWith("fast|",StringComparison.Ordinal))fast++;
                if(kv.Key.StartsWith("ultrafast|",StringComparison.Ordinal))ultra++;
            }
            if(std<10||fast<6||ultra<1||rates.Count>2000)
                throw new InvalidDataException("Incomplete model price table.");
            return this;
        }
        internal bool Covers(PriceBook prior){
            // Never replace a working table with a truncated response.
            foreach(string key in prior.rates.Keys)if(!rates.ContainsKey(key))return false;
            return true;
        }
        internal static PriceBook FromOfficial(string markdown,DateTime utc){
            if(markdown==null || markdown.Length>1000000 ||
                markdown.IndexOf("Prices per 1M tokens",StringComparison.OrdinalIgnoreCase)<0)
                throw new InvalidDataException("Wrong price units.");
            var limit=Regex.Match(markdown,@"up to ([\d,]+) input tokens, including cached input",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
            int boundary;
            if(!limit.Success||!Int32.TryParse(limit.Groups[1].Value,NumberStyles.AllowThousands,Inv,out boundary))
                throw new InvalidDataException("Missing long context boundary.");
            var book=new PriceBook(utc.ToString("yyyy-MM-dd",Inv),boundary);
            string tier="",section="";
            int kind=0;
            using(var reader=new StringReader(markdown)){
                for(string line;(line=reader.ReadLine())!=null;){
                    line=line.Trim();
                    if(!line.StartsWith("|",StringComparison.Ordinal)){
                        kind=0;
                        if(line=="Standard"||line=="Fast")section=Tier(line);
                        if(line.StartsWith("###",StringComparison.Ordinal)){
                            tier="";
                            if(line=="### Standard pricing data")tier="standard";
                            if(line=="### Fast pricing data")tier="fast";
                            if(line=="### Ultrafast pricing data")tier="ultrafast";
                            if(line=="#### Batch")tier="batch";
                            if(line=="#### Flex")tier="flex";
                        }
                        continue;
                    }
                    if(!line.EndsWith("|",StringComparison.Ordinal))continue;
                    string[] row=line.Trim('|').Split('|');
                    for(int i=0;i<row.Length;i++)row[i]=row[i].Trim();
                    if(row.Length==0)continue;
                    if(row[0]=="Model"||row[0]=="Category"){
                        string header=String.Join("|",row);
                        if(tier!=""&&header==Matrix)kind=1;
                        else if(tier!=""&&header==Flat)kind=2;
                        else if(section!=""&&(header=="Category|"+Flat || header=="Category|"+Flat+"|30m write|12h write"))kind=3;
                        else kind=0;
                        continue;
                    }
                    if(kind==0||row[0].StartsWith("---",StringComparison.Ordinal))continue;
                    if(kind==3){
                        if(row[0]=="Codex"&&row.Length>1)book.Add(row[1],section,row,2,true);
                    }else{
                        if(row.Length!=(kind==1?11:4))throw new InvalidDataException("Changed table format.");
                        string name=row[0].Split(' ')[0];
                        book.Add(name,tier,row,1,true);
                    }
                }
            }
            return book.Checked();
        }
        internal string Encode(){
            var sb=new StringBuilder();
            sb.Append("openai-token-rates-v1|").Append(Date).Append('|').Append(Boundary.ToString(Inv)).Append('\n');
            foreach(var kv in fields){
                sb.Append(kv.Key);
                foreach(decimal n in kv.Value)sb.Append('|').Append(n<0?"-":n.ToString(Inv));
                sb.Append('\n');
            }
            return sb.ToString();
        }
        internal static PriceBook Decode(string data) {
            using(var r=new StringReader(data)){
                string[] header=(r.ReadLine()??"").Split('|');
                int boundary;
                if(header.Length!=3||header[0]!="openai-token-rates-v1"||!Int32.TryParse(header[2],NumberStyles.None,Inv,out boundary))
                    throw new InvalidDataException("Invalid cached prices.");
                var result=new PriceBook(header[1],boundary);
                for(string line;(line=r.ReadLine())!=null;){
                    if(line.Length==0)continue;
                    string[] parts=line.Split('|');
                    if(parts.Length!=7&&parts.Length!=12)throw new InvalidDataException("Invalid cached price row.");
                    result.Add(parts[1],parts[0],parts,2,false);
                }
                return result.Checked();
            }
        }
    }
}
