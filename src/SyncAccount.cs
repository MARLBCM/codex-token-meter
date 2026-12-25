using System;
using System.Text;
using System.IO;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace CodexTokenMeter {
    internal static class SyncHash {
        internal static string Hex(byte[] bytes){return BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();}
        internal static string Of(string value){
            using(var sha=SHA256.Create())return Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(value)));
        }
        internal static string Thread(string id){return Of("recall:v1:"+id.ToLowerInvariant());}
        internal static string RandomDevice(){
            byte[] bytes=new byte[32];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(bytes);
            try{return Hex(bytes);}finally{Array.Clear(bytes,0,bytes.Length);}
        }
        internal static string Owner(string user,string account){
            return String.IsNullOrEmpty(user)||String.IsNullOrEmpty(account)?"":Of("owner:v1:"+user+"\n"+account);
        }
    }

    // Only the dedicated generic credential owned by this application is accessed.
    // It is bound to this Windows user on this computer. No credential enumeration.
    internal static class SyncVault {
        const string Target="CodexTokenMeter/PrivateRecall/v1";
        const uint Generic=1,ThisMachine=2;
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct Record {
            public uint Flags,Type;
            public string TargetName,Comment;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
            public uint Size;
            public IntPtr Data;
            public uint Persist,Count;
            public IntPtr Attributes;
            public string Alias,UserName;
        }
        [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true,EntryPoint="CredWriteW")]
        static extern bool CredWrite(ref Record record,uint flags);
        [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true,EntryPoint="CredReadW")]
        static extern bool CredRead(string target,uint type,uint flags,out IntPtr result);
        [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true,EntryPoint="CredDeleteW")]
        static extern bool CredDelete(string target,uint type,uint flags);
        [DllImport("advapi32.dll")]static extern void CredFree(IntPtr p);
        internal static SyncAccount Read(){
            IntPtr ptr;
            if(!CredRead(Target,Generic,0,out ptr)){
                if(Marshal.GetLastWin32Error()==1168)return null;
                throw new IOException("Cannot access the meter credential.");
            }
            try {
                Record record=(Record)Marshal.PtrToStructure(ptr,typeof(Record));
                if(record.Type!=Generic||record.Size==0||record.Size>2560)throw new InvalidDataException();
                byte[] bytes=new byte[record.Size];
                try{
                    Marshal.Copy(record.Data,bytes,0,bytes.Length);
                    var value=new JavaScriptSerializer().Deserialize<SyncAccount>(Encoding.UTF8.GetString(bytes));
                    if(value==null||!value.Valid())throw new InvalidDataException();
                    return value;
                }finally{Array.Clear(bytes,0,bytes.Length);}
            }finally{CredFree(ptr);}
        }
        internal static void Save(SyncAccount profile){
            if(profile==null||!profile.Valid())throw new InvalidDataException();
            byte[] bytes=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(profile));
            if(bytes.Length>2560)throw new InvalidDataException();
            var pin=GCHandle.Alloc(bytes,GCHandleType.Pinned);
            try{
                var record=new Record{Type=Generic,TargetName=Target,Comment="Codex Token Meter · Private site connection",
                    UserName="CodexTokenMeter",Persist=ThisMachine,Size=(uint)bytes.Length,Data=pin.AddrOfPinnedObject()};
                if(!CredWrite(ref record,0))throw new IOException("Cannot save the meter credential.");
            }finally{Array.Clear(bytes,0,bytes.Length);pin.Free();}
        }
        internal static void Remove(){
            if(!CredDelete(Target,Generic,0)&&Marshal.GetLastWin32Error()!=1168)throw new IOException("Disconnect failed.");
        }
    }

    internal sealed class SyncAccount {
        public string origin{get;set;}
        public string service{get;set;}
        public string deviceKey{get;set;}
        public string name{get;set;}
        public string owner{get;set;}
        public string approved{get;set;}
        public bool paused{get;set;}
        public bool text{get;set;}
        internal string Id {get{return SyncHash.Of("recall-device:v1:"+deviceKey);}}
        static readonly Regex Fingerprint=new Regex("^[a-f0-9]{64}$",RegexOptions.CultureInvariant);
        internal static bool IsSite(string s){
            return s!=null&&s.Length<=240&&Regex.IsMatch(s,@"\Ahttps://(?:[a-z0-9][a-z0-9-]{0,62}\.){1,4}chatgpt\.site\z",RegexOptions.CultureInvariant);
        }
        internal bool Valid(){
            return IsSite(origin)&&name!=null&&name.Length>0&&name.Length<=32&&name.IndexOfAny(new[]{'\r','\n','\0'})<0
                &&Regex.IsMatch(service??"",@"\A[A-Za-z0-9._~+/=-]{20,1500}\z",RegexOptions.CultureInvariant)
                &&Fingerprint.IsMatch(deviceKey??"")&&Fingerprint.IsMatch(approved??"")
                &&(owner==""||Fingerprint.IsMatch(owner??""));
        }
        internal string ListPath {get{return Path.Combine(BillingSettings.Folder,"recall-approved-"+approved+".txt");}}
        internal HashSet<string> Legacy(){
            if(!File.Exists(ListPath))return new HashSet<string>();
            string rows=File.ReadAllText(ListPath,Encoding.ASCII);
            if(SyncHash.Of(rows)!=approved)return new HashSet<string>();
            return new HashSet<string>(rows.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries),StringComparer.Ordinal);
        }
        internal void ResetList(){
            try{if(File.Exists(ListPath))File.Delete(ListPath);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    internal sealed class SyncRow {
        internal string Id,Scope,Path;
        internal bool Archived;
        internal string PublicId {get{return SyncHash.Thread(Id);}}
        internal bool Allowed(SyncAccount account,HashSet<string> permitted){
            return Scope==""?permitted.Contains(PublicId):Scope==account.owner;
        }
        internal static List<SyncRow> Read(string home){
            var records=new List<SyncRow>();
            using(var src=new Source(home))
            using(var db=new LocalDb(src.Versioned("state"),80)){
                var columns=new HashSet<string>();
                foreach(string[] row in db.Rows("PRAGMA table_info(threads)",null))columns.Add(row[1]);
                if(!columns.Contains("thread_source")||!columns.Contains("archived"))throw new InvalidDataException();
                string sql="SELECT id,rollout_path,archived,"+(columns.Contains("creator_user_id")?"creator_user_id":"NULL")+
                    ","+(columns.Contains("creator_account_id")?"creator_account_id":"NULL")+
                    " FROM threads WHERE thread_source='user' AND source IN ('vscode','cli')";
                foreach(string f in new[]{"agent_role","attached_thread_parent_id","agent_path"})
                    if(columns.Contains(f))sql+=" AND ("+f+" IS NULL OR "+f+"='')";
                if(columns.Contains("originator"))sql+=" AND originator IN ('Codex Desktop','codex_work_desktop')";
                sql+=" ORDER BY updated_at DESC";
                foreach(string[] row in db.Rows(sql,null)){
                    Guid id;if(!Guid.TryParseExact(row[0],"D",out id))continue;
                    string path;
                    try{path=src.SafePath(row[1],id.ToString("D"));}catch(ArgumentException){continue;}
                    if(path==""||!File.Exists(path)||!SafeFile(home,path))continue;
                    records.Add(new SyncRow{Id=id.ToString("D"),Archived=row[2]=="1",Scope=SyncHash.Owner(row[3],row[4]),Path=path});
                }
            }
            return records;
        }
        static bool SafeFile(string home,string path){
            try{
                if(!System.IO.Path.GetFileName(path).StartsWith("rollout-",StringComparison.OrdinalIgnoreCase))return false;
                string root=System.IO.Path.GetFullPath(home).TrimEnd('\\');
                for(string f=path;!String.Equals(f,root,StringComparison.OrdinalIgnoreCase);f=System.IO.Path.GetDirectoryName(f)){
                    if(String.IsNullOrEmpty(f)||(File.GetAttributes(f)&FileAttributes.ReparsePoint)!=0)return false;
                }
                return true;
            }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
        }
    }
    internal sealed class PairInput {
        public string url{get;set;}
        public string authorization{get;set;}
        public string name{get;set;}
        public string mode{get;set;}
        public string anchor{get;set;}
        public string[] threadIds{get;set;}
    }
    internal static class SyncPair {
        internal static SyncAccount Prepare(PairInput input,List<SyncRow> rows,SyncAccount old,out string approved){
            if(input==null || input.threadIds==null||input.threadIds.Length==0||String.IsNullOrWhiteSpace(input.name)
                ||(input.mode!="visible-and-usage"&&input.mode!="usage-only"))throw new InvalidDataException();
            var url=(input.url??"").Trim().TrimEnd('/').ToLowerInvariant();
            if(!SyncAccount.IsSite(url)||old!=null&&old.origin!=url)throw new InvalidDataException();
            var allow=new HashSet<string>(input.threadIds,StringComparer.OrdinalIgnoreCase);
            var scopes=new HashSet<string>();var legacy=new SortedSet<string>(StringComparer.Ordinal);
            bool found=false;string owner="";
            foreach(var row in rows){
                if(!allow.Contains(row.Id))continue;
                found=true;
                if(row.Scope=="")legacy.Add(row.PublicId);else scopes.Add(row.Scope);
                if(row.Id==input.anchor)owner=row.Scope;
            }
            if(!found||scopes.Count>1)throw new InvalidDataException();
            if(owner==""&&scopes.Count==1)foreach(string s in scopes)owner=s;
            if(old!=null&&old.owner!=""&&old.owner!=owner)throw new InvalidDataException();
            approved=String.Join("\n",legacy);
            var result=new SyncAccount{origin=url,service=input.authorization,deviceKey=old==null?SyncHash.RandomDevice():old.deviceKey,
                owner=owner,name=input.name.Trim(),approved=SyncHash.Of(approved),text=input.mode=="visible-and-usage"};
            if(!result.Valid())throw new InvalidDataException();
            return result;
        }
        // Only an inherited, private input pipe from the trusted setup process.
        // No token command-line argument, config export, response body or diagnostic dump.
        internal static int FromPipe(){
            try{
                if(!Console.IsInputRedirected)return 4;
                string raw;
                using(var reader=new StreamReader(Console.OpenStandardInput(),Encoding.UTF8))raw=reader.ReadLine();
                if(raw==null||raw.Length>2000000)return 5;
                var input=new JavaScriptSerializer().Deserialize<PairInput>(raw);
                var old=SyncVault.Read();
                string ids;
                var acct=Prepare(input,SyncRow.Read(Source.DefaultHome),old,out ids);
                Directory.CreateDirectory(BillingSettings.Folder);
                File.WriteAllText(acct.ListPath,ids,Encoding.ASCII);
                SyncVault.Save(acct);
                if(old!=null&&old.approved!=acct.approved)old.ResetList();
                SyncMenu.Signal();
                using(var status=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false))){
                    status.WriteLine("PAIRED "+acct.Id+" "+(acct.owner==""?"listed-only":"account-bound"));
                }
                return 0;
            }catch{return 6;}
        }
    }
}
