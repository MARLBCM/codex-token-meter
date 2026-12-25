using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace CodexTokenMeter {
    internal sealed class VisibleText {
        public string role{get;set;}
        public long at{get;set;}
        public string text{get;set;}
    }
    internal static class TranscriptFilter {
        const string Mask="〔已隐藏〕";
        const RegexOptions Ignore=RegexOptions.CultureInvariant|RegexOptions.IgnoreCase;
        static readonly TimeSpan Limit=TimeSpan.FromMilliseconds(600);
        static string Replace(string value,string pattern,string with=""){
            return Regex.Replace(value,pattern,with,Ignore,Limit);
        }
        static bool Matches(string value,string pattern){
            return Regex.IsMatch(value,pattern,Ignore,Limit);
        }
        internal static string Clean(string input){
            if(String.IsNullOrWhiteSpace(input))return "";
            string s=input.Replace("\r\n","\n").Replace("\r","\n").Replace("\0","").Trim();
            if(Matches(s,@"^<(?:environment_context|system(?:_reminder)?|developer(?:_instructions)?|app-context|permissions|runtime_context|turn_aborted|skills_instructions|user_instructions|INSTRUCTIONS|tools|context_summary|model_editable_context|memory_context|ide_opened_file|collaboration_mode|agents_md|assistant|subagent_notification)\b|^# AGENTS\.md instructions for "))return "";
            if(s.StartsWith("<send_user_message_question_reply>",StringComparison.Ordinal)){
                var match=Regex.Match(s,@"^<send_user_message_question_reply>\s*([\s\S]+?)\s*</send_user_message_question_reply>$",Ignore,Limit);
                if(!match.Success)return "";
                var answers=new List<string>();
                var rows=new JavaScriptSerializer().DeserializeObject(match.Groups[1].Value) as object[];
                if(rows==null)return "";
                foreach(object row in rows){
                    var a=Wire.Str(row as IDictionary<string,object>,"answer");
                    if(a!="")answers.Add(a);
                }
                s=String.Join("\n",answers);
            }
            if(Matches(s,@"^# (?:Files mentioned by the user|Context from my IDE|User attachments)")){
                var request=Regex.Match(s,@"^#{1,3}\s*My request(?: for Codex)?:[ \t]*\n?([\s\S]*)",Ignore|RegexOptions.Multiline,Limit);
                if(!request.Success)return "";
                s=request.Groups[1].Value;
            }
            s=Replace(s,@"<oai-mem-citation>[\s\S]*?</oai-mem-citation>");
            s=Replace(s,@"<(?:environment_context|app-context|ide_opened_file|ide_selection|system-reminder)\b[^>]*>[\s\S]*?</(?:environment_context|app-context|ide_opened_file|ide_selection|system-reminder)>");
            s=Replace(s,@"<image\b[^>]*>[\s\S]*?</image>");
            s=Replace(s,@"</?(?:image|file_attachment|attachment|image_attachment)\b[^>]*>");
            s=Replace(s,@"!\[[^\]\n]*\]\([^\n]*?\)");
            s=Replace(s,@"\[([^\]\n]+)\]\((?:sandbox:|[a-z]:[\\/]|file://|/)[^)\n]*\)","$1");
            s=Replace(s,@"(?:[A-Za-z]:[\\/]|/)(?:Users|home)[\\/][^/\\\s<>]+[\\/]AppData[\\/]Local[\\/]Temp[\\/]codex-clipboard-[a-z0-9-]+\.\w+");
            s=Replace(s,@"data:(?:image|application|audio|video)/[\w+.-]+;base64,[a-z0-9=+/._-]+");
            s=Replace(s,@"-----BEGIN [^\n-]*PRIVATE KEY-----[\s\S]*?(?:-----END [^\n-]*PRIVATE KEY-----|$)",Mask);
            s=Replace(s,@"(?<![a-z0-9_])(?:sk-(?:proj-|svcacct-)?[a-z0-9_-]{12,}|gh[pousr]_[a-z0-9_]{12,}|github_pat_[a-z0-9_-]+|AIza[0-9a-z_-]{30,}|AKIA[0-9a-z]{16}|xox[baprs]-[a-z0-9_-]+|eyJ[a-z0-9_-]{8,}\.[a-z0-9_-]{8,}\.[a-z0-9_-]{6,})(?![a-z0-9_])",Mask);
            s=Replace(s,@"(https?://)[^\s/@:]+:[^\s/@]+@","$1"+Mask+"@");
            s=Replace(s,@"((?:bearer|basic)\s+)[a-z0-9_.+/=-]{10,}","$1"+Mask);
            s=Replace(s,@"((?:authorization|set-cookie|cookie|api[_-]?key|openai[_-]?api[_-]?key|refresh[_-]?token|access[_-]?token|client[_-]?secret|password|secret|passwd|私钥|密钥|密码|令牌)[""']?\s*[:=：]\s*)[^\n]+","$1"+Mask);
            s=Replace(s,@"([?&](?:sig|token|access_token|key|signature|X-Amz-Signature)=)[^&\s)]+","$1"+Mask);
            s=Replace(s,@"(?:[A-Za-z]:[\\/]|/)(?:Users|home)[\\/][^/\\\s<>]+[\\/]","~/");
            s=Replace(s,@"[a-z0-9+/_=-]{350,}",Mask);
            s=Regex.Replace(s,@"^::(?:browser-complete|artifact|open-file|app-action)\{.*\}$","",Ignore|RegexOptions.Multiline,Limit);
            s=Replace(s,@"\n{4,}","\n\n\n").Trim();
            if(Matches(s,@"<environment_context|<app-context|<oai-mem-citation>|<send_user_message|<image\b|<developer|# Files mentioned by the user|BEGIN [A-Z ]*PRIVATE KEY|codex-clipboard-[0-9a-f-]{12}"))return "";
            return s;
        }
    }

    // A separate worker tails records using a strict allowlist. No output,
    // reasoning, attachments, system messages or raw log lines go on the wire.
    internal sealed class SyncTranscript {
        readonly List<VisibleText> messages=new List<VisibleText>(),legacy=new List<VisibleText>();
        readonly string expected;
        readonly bool includeText;
        readonly Meter meter;
        internal readonly SyncMetrics Metrics=new SyncMetrics();
        internal readonly string FileName;
        internal bool Verified{get;private set;}
        internal bool TextLimited{get;private set;}
        internal long Position{get;private set;}
        internal long Stamp=0;
        internal int TextVersion{get;private set;}
        internal int SentVersion=-1,SentCalls=-1;
        internal bool SentArchived=false;
        internal string Pricing="";
        bool mainUsers,mainReplies;
        int textBytes;
        const int Max=24000000;
        static readonly Regex LineHeader=new Regex(@"""type""\s*:\s*""(session_meta|turn_context|token_usage_record|response_item|event_msg)""",RegexOptions.CultureInvariant|RegexOptions.Compiled);
        static readonly Regex MessageHeader=new Regex(@"""type""\s*:\s*""message""",RegexOptions.CultureInvariant|RegexOptions.Compiled);
        static readonly Regex EventHeader=new Regex(@"""type""\s*:\s*""(task_started|turn_started|task_complete|turn_complete|turn_aborted|turn_failed|token_count|user_message|agent_message)""",RegexOptions.CultureInvariant|RegexOptions.Compiled);
        internal SyncTranscript(string path,string id,bool visible=true){
            includeText=visible;
            expected=id;FileName=path;meter=new Meter(id);meter.OnUsage=Metrics.Add;
        }
        internal List<VisibleText> Visible(){
            var result=new List<VisibleText>();
            if(TextLimited)return result;
            result.AddRange(messages);
            foreach(var m in legacy)if(m.role=="user"?!mainUsers:!mainReplies)result.Add(m);
            // Preserve file order for messages with the same timestamp.
            if(!mainUsers||!mainReplies)result=System.Linq.Enumerable.ToList(System.Linq.Enumerable.OrderBy(result,m=>m.at));
            for(int i=result.Count-1;i>0;i--){
                var a=result[i];var b=result[i-1];
                if(a.at==b.at&&a.role==b.role&&a.text==b.text)result.RemoveAt(i);
            }
            if(!result.Exists(m=>m.role=="user"))result.Clear();
            return result;
        }
        void LimitText(){TextLimited=true;messages.Clear();legacy.Clear();}
        void Append(string role,string text,long at,bool backup){
            if(text=="")return;
            textBytes+=Encoding.UTF8.GetByteCount(text)+65;
            if(textBytes>2700000||messages.Count>=30000){LimitText();return;}
            if(!backup){if(role=="user")mainUsers=true;else mainReplies=true;}
            (backup?legacy:messages).Add(new VisibleText{role=role,text=text,at=at});TextVersion++;
        }
        static bool IsTrue(IDictionary<string,object> p,string key){
            return String.Equals(Wire.Str(p,key),"true",StringComparison.OrdinalIgnoreCase);
        }
        internal void Feed(string line){
            string head=line.Substring(0,Math.Min(512,line.Length));
            var header=LineHeader.Match(head);if(!header.Success)return;
            string type=header.Groups[1].Value;
            if(type=="response_item"&&!MessageHeader.IsMatch(head))return;
            if(type=="event_msg"&&!EventHeader.IsMatch(head))return;
            if(type=="session_meta"){
                var meta=Wire.Sub(new JavaScriptSerializer{MaxJsonLength=Max,RecursionLimit=30}.DeserializeObject(line) as IDictionary<string,object>,"payload");
                if(!String.Equals(Wire.Str(meta,"id"),expected,StringComparison.OrdinalIgnoreCase)
                    ||Wire.Str(meta,"parent_thread_id")!=""||Wire.Str(meta,"agent_role")!=""||Wire.Str(meta,"attached_thread_parent_id")!=""
                    ||Wire.Str(meta,"thread_source")=="subagent"||Wire.Sub(meta,"source")!=null)throw new InvalidDataException("Unsupported thread");
                Verified=true;return;
            }
            if(!Verified)return;
            bool fallback=type=="event_msg"&&(head.Contains("\"user_message\"")||head.Contains("\"agent_message\""));
            if(type!="response_item"&&!fallback){
                if(line.Length<=131072)meter.Read(line);
                return;
            }
            if(TextLimited||!includeText)return;
            if(line.Length>Max){LimitText();return;}
            var obj=new JavaScriptSerializer{MaxJsonLength=Max,RecursionLimit=32}.DeserializeObject(line) as IDictionary<string,object>;
            var p=Wire.Sub(obj,"payload");
            string kind=Wire.Str(p,"type");
            if(fallback&&(kind!="user_message"&&kind!="agent_message"))return;
            if(!fallback&&(Wire.Str(obj,"type")!="response_item"||kind!="message"))return;
            DateTime at;
            if(!DateTime.TryParse(Wire.Str(obj,"timestamp"),CultureInfo.InvariantCulture,DateTimeStyles.AdjustToUniversal|DateTimeStyles.AssumeUniversal,out at))return;
            string role=fallback?(kind=="user_message"?"user":"assistant"):Wire.Str(p,"role");
            string phase=Wire.Str(p,"phase");
            if((role!="assistant"&&role!="user")||(role=="assistant"&&phase!=""&&phase!="final_answer")
                ||IsTrue(p,"hidden")||IsTrue(p,"is_hidden_from_conversation")||Wire.Str(p,"status")=="incomplete")return;
            var pieces=new List<string>();
            if(fallback)pieces.Add(TranscriptFilter.Clean(Wire.Str(p,"message")));
            else{
                object content;
                if(p==null||!p.TryGetValue("content",out content)||!(content is object[]))return;
                foreach(var item in (object[])content){
                    var part=item as IDictionary<string,object>;
                    if(Wire.Str(part,"type")!=(role=="user"?"input_text":"output_text"))continue;
                    object v;if(part==null||!part.TryGetValue("text",out v)||!(v is string))continue;
                    string text=TranscriptFilter.Clean((string)v);
                    if(text!="")pieces.Add(text);
                }
            }
            Append(role,String.Join("\n",pieces).Trim(),SyncMetrics.Epoch(at),fallback);
        }
        static readonly byte[] ImagePrefix=Encoding.ASCII.GetBytes("data:image/");
        static readonly byte[] ImageField=Encoding.ASCII.GetBytes("\"image_url\"");
        static bool BytesAt(byte[] data,int start,int end,byte[] pattern){
            if(start<0||start+pattern.Length>end)return false;
            for(int i=0;i<pattern.Length;i++)if(data[start+i]!=pattern[i])return false;
            return true;
        }
        // Discard a data URL as it arrives. Keep the two quotes and the JSON
        // around it so text adjacent to multiple screenshots remains readable.
        static void AppendFiltered(MemoryStream line,byte[] chunk,int start,int length,ref bool inImage){
            if(inImage){
                int end=Array.IndexOf(chunk,(byte)34,start,length);
                if(end<0)return;
                length-=end-start;start=end;inImage=false;
            }
            int scan=Math.Max(0,(int)line.Length-ImagePrefix.Length);
            line.Write(chunk,start,length);
            byte[] data=line.GetBuffer();int last=(int)line.Length;
            while(scan<last){
                int p=Array.IndexOf(data,(byte)'d',scan,last-scan);
                if(p<0)return;
                scan=p+1;
                if(p<15||data[p-1]!=34||!BytesAt(data,p,last,ImagePrefix))continue;
                int k=p-2;
                while(k>=0&&(data[k]==32||data[k]==9))k--;
                if(k<0||data[k--]!=':')continue;
                while(k>=0&&(data[k]==32||data[k]==9))k--;
                int first=k-ImageField.Length+1;
                if(!BytesAt(data,first,last,ImageField)||first>0&&data[first-1]=='\\')continue;
                int close=Array.IndexOf(data,(byte)34,p,last-p);
                if(close<0){line.SetLength(p);inImage=true;return;}
                Buffer.BlockCopy(data,close,data,p,last-close);
                last-=close-p;line.SetLength(last);
            }
        }
        internal void Read(Func<bool> stop) {
            using(var input=new FileStream(FileName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,65536,FileOptions.SequentialScan)){
                long end=input.Length;
                if(end<=Position)return;
                input.Position=Position;
                byte[] buffer=new byte[65536];bool ignore=false,inImage=false,checkedHeader=false;
                using(var line=new MemoryStream()){
                    while(input.Position<end){
                        if(stop())return;
                        int n=input.Read(buffer,0,(int)Math.Min(buffer.Length,end-input.Position));if(n==0)break;
                        int cursor=0;
                        while(cursor<n){
                            int nl=Array.IndexOf(buffer,(byte)10,cursor,n-cursor);
                            int length=(nl<0?n:nl)-cursor;
                            if(!ignore&&!checkedHeader&&line.Length+length>=512){
                                int nHead=512-(int)line.Length;
                                string head=Encoding.UTF8.GetString(line.GetBuffer(),0,(int)line.Length)+Encoding.UTF8.GetString(buffer,cursor,nHead);
                                var match=LineHeader.Match(head);var kind=match.Groups[1].Value;
                                ignore=!match.Success||(kind=="response_item"&&(!includeText||!MessageHeader.IsMatch(head)))||(kind=="event_msg"&&!EventHeader.IsMatch(head));
                                checkedHeader=true;
                            }
                            if(!ignore){
                                if(line.Length+length>Max){ignore=true;LimitText();}
                                else AppendFiltered(line,buffer,cursor,length,ref inImage);
                            }
                            if(nl<0)break;
                            if(!ignore&&line.Length>1){
                                try{Feed(Encoding.UTF8.GetString(line.GetBuffer(),0,(int)line.Length));}
                                catch(RegexMatchTimeoutException){LimitText();}
                                catch(ArgumentException){LimitText();}
                                catch(InvalidOperationException){LimitText();}
                            }
                            cursor=nl+1;
                            Position=input.Position-n+cursor;ignore=false;checkedHeader=false;inImage=false;line.SetLength(0);
                        }
                    }
                }
            }
        }
    }
}
