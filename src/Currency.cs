using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace CodexTokenMeter {
    internal sealed class Currency {
        internal readonly string Code,Symbol,ChineseName,EnglishName;
        Currency(string code,string symbol,string chinese,string english){
            Code=code;Symbol=symbol;ChineseName=chinese;EnglishName=english;
        }
        internal static readonly Currency[] All={
            new Currency("USD","$","美元","US dollar"),
            new Currency("CNY","¥","人民币","Chinese yuan"),
            new Currency("EUR","€","欧元","Euro"),
            new Currency("GBP","£","英镑","British pound"),
            new Currency("HKD","HK$","港币","Hong Kong dollar"),
            new Currency("TWD","NT$","新台币","New Taiwan dollar"),
            new Currency("JPY","JP¥","日元","Japanese yen"),
            new Currency("SGD","S$","新加坡元","Singapore dollar"),
            new Currency("CAD","C$","加元","Canadian dollar"),
            new Currency("AUD","A$","澳元","Australian dollar"),
            new Currency("KRW","₩","韩元","South Korean won"),
            new Currency("INR","₹","印度卢比","Indian rupee"),
            new Currency("CHF","CHF ","瑞士法郎","Swiss franc"),
            new Currency("NZD","NZ$","新西兰元","New Zealand dollar"),
            new Currency("BRL","R$","巴西雷亚尔","Brazilian real"),
            new Currency("MXN","MX$","墨西哥比索","Mexican peso"),
            new Currency("THB","฿","泰铢","Thai baht"),
            new Currency("MYR","RM","马来西亚林吉特","Malaysian ringgit"),
            new Currency("PHP","₱","菲律宾比索","Philippine peso"),
            new Currency("IDR","Rp","印尼盾","Indonesian rupiah"),
            new Currency("MOP","MOP$","澳门元","Macanese pataca")
        };
        internal static Currency Lookup(string code){
            foreach(var item in All)if(item.Code==code)return item;
            return null;
        }
        internal static string Automatic(bool english,string localCode){
            if(!english){
                switch(localCode){
                    case "HKD":case "TWD":case "MOP":case "SGD":return localCode;
                    default:return "CNY";
                }
            }
            if(localCode=="CNY"||localCode=="TWD"||localCode=="MOP"||Lookup(localCode)==null)return "USD";
            return localCode;
        }
        internal string Name(UiText text){return Code+"  "+(text.IsEnglish?EnglishName:ChineseName);}
    }

    internal sealed class FxRate {
        internal readonly Currency Currency;
        internal readonly decimal Rate;
        internal readonly string Date;
        internal string Code {get{return Currency.Code;}}
        internal static readonly FxRate USD=new FxRate(Currency.All[0],1m,"");
        internal FxRate(Currency currency,decimal rate,string date){
            Currency=currency;Rate=rate;Date=date;
        }
        internal string Format(decimal usd,bool shortForm=false){
            decimal value=usd*Rate;
            string prefix=Currency.Symbol;
            if(value>0 && value<0.000001m)return "<"+prefix+"0.000001";
            bool integer=Code=="JPY"||Code=="KRW"||Code=="IDR";
            string fmt=value>0&&value<0.01m?"0.00####":
                (value>0 && value<1m && !shortForm ?"0.00##":integer&&value>=1?"N0":"N2");
            if(shortForm && value>=1000000m)return prefix+Texts.Count((long)Math.Min(value,Int64.MaxValue),false);
            return prefix+value.ToString(fmt,CultureInfo.InvariantCulture);
        }
        internal string Conversion(){
            return Code=="USD"?"USD":"1 USD = "+Rate.ToString("0.########",CultureInfo.InvariantCulture)+" "+Code;
        }
    }

    internal sealed class ExchangeBook {
        // The URL is identical for every user, regardless of language, region or selection.
        internal const string Url="https://api.frankfurter.dev/v2/rates?base=USD&quotes=CNY,EUR,GBP,HKD,TWD,JPY,SGD,CAD,AUD,KRW,INR,CHF,NZD,BRL,MXN,THB,MYR,PHP,IDR,MOP";
        readonly Dictionary<string,FxRate> rates=new Dictionary<string,FxRate>(StringComparer.Ordinal);
        internal FxRate Get(string code){
            FxRate rate;return rates.TryGetValue(code,out rate)?rate:FxRate.USD;
        }
        internal int Count {get{return rates.Count+1;}}
        internal static ExchangeBook Decode(string json){
            var result=new ExchangeBook();
            var parser=new JavaScriptSerializer{MaxJsonLength=65536,RecursionLimit=8};
            var rows=parser.Deserialize<Dictionary<string,object>[]>(json);
            if(rows==null || rows.Length>100)throw new InvalidDataException("Invalid exchange rates.");
            foreach(var row in rows){
                string code=Wire.Str(row,"quote"),date=Wire.Str(row,"date");
                Currency currency=Currency.Lookup(code);
                if(currency==null||code=="USD")continue;
                DateTime day;decimal rate;
                if(Wire.Str(row,"base")!="USD"||!DateTime.TryParseExact(date,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out day)
                    ||day>DateTime.UtcNow.Date.AddDays(1)||day.Year<2020||!row.ContainsKey("rate")
                    ||!Decimal.TryParse(Convert.ToString(row["rate"],CultureInfo.InvariantCulture),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out rate)
                    ||rate<=0||rate>1000000m||result.rates.ContainsKey(code))throw new InvalidDataException("Invalid reference rate.");
                result.rates[code]=new FxRate(currency,rate,date);
            }
            if(result.Count!=Currency.All.Length)throw new InvalidDataException("Incomplete exchange rates.");
            return result;
        }
        internal string Encode(){
            var rows=new List<object>();
            foreach(var c in Currency.All){
                if(c.Code=="USD")continue;
                FxRate f=Get(c.Code);
                rows.Add(new {date=f.Date,@base="USD",quote=c.Code,rate=f.Rate});
            }
            return new JavaScriptSerializer().Serialize(rows);
        }
        internal ExchangeBook KeepNewer(ExchangeBook previous){
            foreach(var item in previous.rates)
                if(String.CompareOrdinal(item.Value.Date,rates[item.Key].Date)>0)rates[item.Key]=item.Value;
            return this;
        }
    }
}
