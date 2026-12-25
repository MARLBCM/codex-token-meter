using System;
using System.IO;
using System.Text;
using System.Net;
using System.Reflection;
using System.Globalization;
using System.Diagnostics;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace CodexTokenMeter {
    // Only a release signed by the publisher and newer than the running
    // version is eligible. The manifest never supplies URLs or commands.
    internal sealed class UpdateRelease {
        internal const string Project="MARLBCM/codex-token-meter";
        internal const string FileName="CodexTokenMeter.exe";
        internal const string Format="codex-token-meter-update-v1";
        internal const int Limit=16*1024*1024,MaxManifest=8192;
        internal const string Releases="https://github.com/"+Project+"/releases/";
        internal const string Latest=Releases+"latest/download/update.json";
        internal readonly Version Version;
        internal readonly int Size;
        internal readonly string Hash,HelperHash;
        internal string Url {get{return Releases+"download/v"+Version.ToString(3)+"/"+FileName;}}
        internal string Tag {get{return "v"+Version.ToString(3);}}
        static readonly Regex Stable=new Regex(@"\A(?:0|[1-9][0-9]{0,4})(?:\.(?:0|[1-9][0-9]{0,4})){2}\z",RegexOptions.CultureInvariant);
        static readonly Regex Hex=new Regex(@"\A[0-9a-f]{64}\z",RegexOptions.CultureInvariant);
        internal static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        UpdateRelease(Version version,int size,string hash,string helperHash){
            Version=version;Size=size;Hash=hash;HelperHash=helperHash;
        }
        internal static Version ParseVersion(string value){
            Version v;
            if(!Stable.IsMatch(value??"")||!Version.TryParse(value,out v)||v.Major>=65535||v.Minor>=65535||v.Build>=65535)
                throw new InvalidDataException("Invalid stable release.");
            return v;
        }
        internal static byte[] PublicKey(){
            using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("update-key.txt"))
            using(var reader=new StreamReader(s,Utf8)){
                byte[] key=Convert.FromBase64String(reader.ReadToEnd().Trim());
                if(key.Length!=384)throw new InvalidDataException("Publisher key missing.");
                return key;
            }
        }
        internal static string Sha(byte[] bytes){
            using(var hash=SHA256.Create())return SyncHash.Hex(hash.ComputeHash(bytes));
        }
        internal static string FileHash(string path){
            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var hash=SHA256.Create())return SyncHash.Hex(hash.ComputeHash(file));
        }
        internal static UpdateRelease Parse(byte[] payload){
            if(payload==null||payload.Length<100||payload.Length>MaxManifest)throw new InvalidDataException();
            var data=Wire.Json(Utf8.GetString(payload));
            if(data==null||data.Count!=8||Wire.Str(data,"format")!=Format||Wire.Str(data,"repository")!=Project
                ||Wire.Str(data,"file")!=FileName)throw new InvalidDataException();
            string version=Wire.Str(data,"version"),hash=Wire.Str(data,"sha256"),helper=Wire.Str(data,"helperSha256");
            Version v=ParseVersion(version);
            object value;
            if(!data.TryGetValue("size",out value)||!(value is int)||!Hex.IsMatch(hash)||!Hex.IsMatch(helper))throw new InvalidDataException();
            int size=(int)value;
            if(size<65536||size>Limit)throw new InvalidDataException();
            byte[] signature=Convert.FromBase64String(Wire.Str(data,"signature"));
            if(signature.Length!=384)throw new InvalidDataException();
            string message=String.Join("\n",new[]{Format,Project,version,FileName,size.ToString(CultureInfo.InvariantCulture),hash,helper,""});
            using(var rsa=new RSACng()){
                rsa.ImportParameters(new RSAParameters{Modulus=PublicKey(),Exponent=new byte[]{1,0,1}});
                if(!rsa.VerifyData(Utf8.GetBytes(message),signature,HashAlgorithmName.SHA256,RSASignaturePadding.Pss))
                    throw new InvalidDataException("Invalid release signature.");
            }
            return new UpdateRelease(v,size,hash,helper);
        }
        internal bool NewerThan(string current){return Version.CompareTo(ParseVersion(current))>0;}
        internal void VerifyBytes(byte[] body){
            if(body==null||body.Length!=Size||Sha(body)!=Hash)throw new InvalidDataException("Invalid download.");
        }
        internal void VerifyFile(string path){
            var file=new FileInfo(path);
            if(!file.Exists||file.Length!=Size||(file.Attributes&FileAttributes.ReparsePoint)!=0||FileHash(path)!=Hash)
                throw new InvalidDataException("Package integrity check failed.");
            var vi=FileVersionInfo.GetVersionInfo(path);
            var assembly=AssemblyName.GetAssemblyName(path);
            if(vi.ProductName!="Codex Token Meter"||vi.FileVersion!=Version.ToString(3)+".0"
                ||assembly.Name!="CodexTokenMeter"||assembly.Version.ToString()!=vi.FileVersion)
                throw new InvalidDataException("Wrong application version.");
        }
    }

    internal sealed class ReleaseSource {
        readonly object gate=new object();
        HttpWebRequest current;
        volatile bool stopped;
        internal void Cancel(){
            stopped=true;
            lock(gate){if(current!=null)current.Abort();}
        }
        internal static bool Allowed(Uri url,string target) {
            if(url==null||!url.IsAbsoluteUri||url.Scheme!=Uri.UriSchemeHttps||!url.IsDefaultPort||
                url.UserInfo!=""||url.Fragment!="")return false;
            if(url.Host=="github.com"){
                if(url.Query!="")return false;
                if(url.AbsoluteUri==target)return true;
                if(target!=UpdateRelease.Latest)return false;
                return Regex.IsMatch(url.AbsolutePath,@"\A/MARLBCM/codex-token-meter/releases/download/v[0-9]+\.[0-9]+\.[0-9]+/update\.json\z",RegexOptions.CultureInvariant);
            }
            return url.Host=="release-assets.githubusercontent.com"||url.Host=="objects.githubusercontent.com"||
                url.Host=="github-releases.githubusercontent.com";
        }
        internal static byte[] ReadBounded(Stream data,int maximum,Func<bool> cancelled){
            if(maximum<=0||maximum>UpdateRelease.Limit)throw new InvalidDataException();
            var buffer=new byte[16384];
            using(var output=new MemoryStream()){
                int n;
                while((n=data.Read(buffer,0,buffer.Length))>0){
                    if(cancelled())throw new OperationCanceledException();
                    if(output.Length+n>maximum)throw new InvalidDataException("Download too large.");
                    output.Write(buffer,0,n);
                }
                return output.ToArray();
            }
        }
        byte[] Fetch(string target,int limit){
            var url=new Uri(target);
            if((int)ServicePointManager.SecurityProtocol!=0)ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            for(int i=0;i<6;i++){
                if(!Allowed(url,target))throw new InvalidDataException("Unexpected release location.");
                var req=(HttpWebRequest)WebRequest.Create(url);
                req.Method="GET";req.AllowAutoRedirect=false;req.UseDefaultCredentials=false;
                req.UserAgent="CodexTokenMeter/"+Program.Release;
                req.Accept="application/octet-stream, application/json";
                req.Timeout=15000;req.ReadWriteTimeout=15000;
                req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
                lock(gate){if(stopped)throw new OperationCanceledException();current=req;}
                try{
                    using(var response=(HttpWebResponse)req.GetResponse()){
                        int code=(int)response.StatusCode;
                        if(code==301||code==302||code==303||code==307||code==308){
                            string location=response.Headers["Location"];
                            Uri next;
                            if(String.IsNullOrEmpty(location)||!Uri.TryCreate(url,location,out next)||!Allowed(next,target))
                                throw new InvalidDataException("Untrusted redirect.");
                            url=next;continue;
                        }
                        if(code!=200||response.ContentLength>limit)throw new InvalidDataException();
                        using(var stream=response.GetResponseStream())return ReadBounded(stream,limit,()=>stopped);
                    }
                }catch(WebException ex){if(ex.Response!=null)ex.Response.Dispose();throw;}
                finally{lock(gate)current=null;}
            }
            throw new InvalidDataException("Too many redirects.");
        }
        internal byte[] Manifest(){return Fetch(UpdateRelease.Latest,UpdateRelease.MaxManifest);}
        internal byte[] Download(UpdateRelease release){
            var body=Fetch(release.Url,release.Size);release.VerifyBytes(body);return body;
        }
    }
}
