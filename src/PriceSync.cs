using System;
using System.IO;
using System.Text;
using System.Net;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;

namespace CodexTokenMeter {
    internal sealed class BillingSettings {
        internal static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CodexTokenMeter");
        readonly string path,region;
        internal string PreferredCurrency="",PreferredTier="",ConfiguredTier="standard";
        internal bool Show=true,Online=true;
        internal string FallbackTier {get{return PreferredTier==""?ConfiguredTier:PreferredTier;}}
        internal string Unit(UiText text){
            return PreferredCurrency==""?Currency.Automatic(text.IsEnglish,region):PreferredCurrency;
        }
        internal static BillingSettings ForUser(){
            return new BillingSettings(Folder,RegionInfo.CurrentRegion.ISOCurrencySymbol,Source.DefaultHome);
        }
        internal BillingSettings(string dir,string localCode,string codexHome){
            region=localCode;
            if(codexHome!=null)ConfiguredTier=ReadTier(Path.Combine(codexHome,"config.toml"));
            if(dir==null){Online=false;return;}
            path=Path.Combine(dir,"billing.txt");
            try{
                if(!File.Exists(path)||new FileInfo(path).Length>512)return;
                foreach(string line in File.ReadAllLines(path)){
                    string[] p=line.Split('=');
                    if(p.Length!=2)continue;
                    if(p[0]=="currency"&&Currency.Lookup(p[1])!=null)PreferredCurrency=p[1];
                    if(p[0]=="tier"&&(p[1]=="standard"||p[1]=="fast"||p[1]=="ultrafast"))PreferredTier=p[1];
                    if(p[0]=="cost")Show=p[1]!="off";
                    if(p[0]=="sync")Online=p[1]!="off";
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
        }
        internal static string ReadTier(string file){
            // Read only the top-level service_tier setting. Never send config off device.
            try{
                if(!File.Exists(file))return "standard";
                foreach(string source in File.ReadLines(file)){
                    string line=source.Trim();
                    if(line.StartsWith("[",StringComparison.Ordinal))break;
                    if(!line.StartsWith("service_tier",StringComparison.Ordinal))continue;
                    var match=Regex.Match(line,@"^service_tier\s*=\s*[""']([a-zA-Z_]+)[""']\s*(?:#.*)?$");
                    if(match.Success){
                        string value=PriceBook.Tier(match.Groups[1].Value);
                        return value==""?"standard":value;
                    }
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
            return "standard";
        }
        internal bool Save(){
            if(path==null)return false;
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path,"currency="+PreferredCurrency+"\ntier="+PreferredTier+"\ncost="+(Show?"on":"off")+
                    "\nsync="+(Online?"on":"off")+"\n",new UTF8Encoding(false));
                return true;
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
            return false;
        }
    }

    internal sealed class PriceSync {
        const string Table="openai-prices.txt",Fx="exchange-rates.json";
        readonly string folder;
        internal PriceBook Prices {get;private set;}
        internal ExchangeBook Exchange {get;private set;}
        internal bool Busy {get;private set;}
        internal bool PriceOffline {get;private set;}
        internal bool FxOffline {get;private set;}
        internal bool Checked {get;private set;}
        internal DateTime NextCheck {get;private set;}
        internal static string Bundled(string name){
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using(var reader=new StreamReader(stream,Encoding.UTF8))return reader.ReadToEnd();
        }
        internal PriceSync(string dir){
            folder=dir;
            Prices=PriceBook.Decode(Bundled(Table));
            Exchange=ExchangeBook.Decode(Bundled(Fx));
            if(folder==null)return;
            DateTime pricesTime=DateTime.MinValue,fxTime=DateTime.MinValue;
            try{
                string file=Path.Combine(folder,Table);
                var cached=PriceBook.Decode(Read(file));
                if(String.CompareOrdinal(cached.Date,Prices.Date)>=0 && cached.Covers(Prices)){
                    Prices=cached;pricesTime=File.GetLastWriteTimeUtc(file);
                }
            }catch(Exception){ /* Stale, incomplete or unavailable cache. */ }
            try{
                string file=Path.Combine(folder,Fx);
                Exchange=ExchangeBook.Decode(Read(file)).KeepNewer(Exchange);
                fxTime=File.GetLastWriteTimeUtc(file);
            }catch(Exception){ /* The dated built-in exchange rates remain usable. */ }
            DateTime checkedAt=pricesTime<fxTime?pricesTime:fxTime;
            if(checkedAt>DateTime.MinValue&&checkedAt<=DateTime.UtcNow){
                NextCheck=checkedAt.AddHours(24);Checked=true;
            }
        }
        static string Read(string file){
            var info=new FileInfo(file);
            if(!info.Exists||info.Length>250000)throw new InvalidDataException();
            return File.ReadAllText(file,Encoding.UTF8);
        }
        void Save(string name,string data){
            if(folder==null)return;
            string tmp=null;
            try{
                Directory.CreateDirectory(folder);
                string path=Path.Combine(folder,name);
                tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                File.WriteAllText(tmp,data,new UTF8Encoding(false));
                if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
            finally{try{if(tmp!=null&&File.Exists(tmp))File.Delete(tmp);}catch{}}
        }

        // Two fixed HTTPS GET requests. No redirects, cookies, auth, user
        // identifiers, model names or conversation data are part of a request.
        internal static string Download(string url){
            if(url!=PriceBook.Url&&url!=ExchangeBook.Url)throw new InvalidOperationException();
            // Legacy Framework applications can default to obsolete protocols.
            // Prefer Windows defaults when available, otherwise require TLS 1.2.
            if((int)ServicePointManager.SecurityProtocol!=0)ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            var request=(HttpWebRequest)WebRequest.Create(url);
            request.Method="GET";request.AllowAutoRedirect=false;request.UseDefaultCredentials=false;
            request.UserAgent="CodexTokenMeter/"+Program.Release;
            request.Accept=url==PriceBook.Url?"text/markdown":"application/json";
            request.Timeout=10000;request.ReadWriteTimeout=10000;
            request.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
            using(var response=(HttpWebResponse)request.GetResponse()){
                if(response.StatusCode!=HttpStatusCode.OK||response.ContentLength>1000000)throw new InvalidDataException();
                using(var stream=response.GetResponseStream())
                using(var reader=new StreamReader(stream,new UTF8Encoding(false,true))){
                    var b=new StringBuilder();
                    char[] buffer=new char[8192];int read;
                    while((read=reader.Read(buffer,0,buffer.Length))>0){
                        if(b.Length+read>1000000)throw new InvalidDataException();
                        b.Append(buffer,0,read);
                    }
                    return b.ToString();
                }
            }
        }
        internal void Refresh(bool force,Action<Action> post,Action updated,Func<string,string> fetch=null){
            if(Busy||(!force&&DateTime.UtcNow<NextCheck))return;
            Busy=true;
            PriceBook oldPrices=Prices;
            ExchangeBook oldRates=Exchange;
            ThreadPool.QueueUserWorkItem(delegate{
                PriceBook table=null;ExchangeBook rates=null;
                try{
                    string source=fetch==null?Download(PriceBook.Url):fetch(PriceBook.Url);
                    var incoming=PriceBook.FromOfficial(source,DateTime.UtcNow);
                    if(incoming.Covers(oldPrices)){
                        table=incoming;Save(Table,table.Encode());
                    }
                }catch(Exception){ /* Keep the last validated table on network or schema errors. */ }
                try{
                    string source=fetch==null?Download(ExchangeBook.Url):fetch(ExchangeBook.Url);
                    rates=ExchangeBook.Decode(source).KeepNewer(oldRates);Save(Fx,rates.Encode());
                }catch(Exception){ /* Price and FX refreshes may fail independently. */ }
                post(delegate{
                    if(table!=null)Prices=table;
                    if(rates!=null)Exchange=rates;
                    PriceOffline=table==null;FxOffline=rates==null;
                    Checked=true;Busy=false;
                    NextCheck=DateTime.UtcNow.AddHours(PriceOffline||FxOffline?1:24);
                    updated();
                });
            });
        }
    }
}
