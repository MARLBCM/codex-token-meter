using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using CodexTokenMeter;

// Synthetic data and an in-memory transport only. This test never opens
// Credential Manager, the live Codex directory, a browser or a network connection.
class SyncTest {
    const string Id="aaaaaaaa-cccc-4012-81bb-000000000001";
    const string B="aaaaaaaa-cccc-4012-81bb-000000000002";
    static int checks,errors;
    static JavaScriptSerializer js=new JavaScriptSerializer{MaxJsonLength=8000000};
    static UTF8Encoding utf=new UTF8Encoding(false);
    static void Test(bool ok,string what){checks++;if(!ok){errors++;Console.WriteLine("FAIL "+what);}}
    static string Record(int sec,string type,object payload){
        var at=new DateTime(2026,12,2,15,59,55,DateTimeKind.Utc).AddSeconds(sec);
        return js.Serialize(new {timestamp=at.ToString("o",CultureInfo.InvariantCulture),type=type,payload=payload})+"\n";
    }
    static string Message(int sec,string role,string text,string phase=null){
        return Record(sec,"response_item",new{type="message",role=role,phase=phase,
          content=new object[]{new {type=role=="user"?"input_text":"output_text",text=text},
          new{type="input_image",image_url="OMIT_ATTACHMENT"}}});
    }
    static string Count(int sec,int total){
        return Record(sec,"token_usage_record",new {model="gpt-6.3-astra",thread_id=Id,turn_id="a",
            thread_token_usage=new{input_tokens=total*800,output_tokens=total*200,cached_input_tokens=total*600,reasoning_output_tokens=total*25,total_tokens=total*1000},
            usage=new{input_tokens=800,output_tokens=200,cached_input_tokens=600,reasoning_output_tokens=25,total_tokens=1000}});
    }
    static Dictionary<string,object> State(string name){
        return new Dictionary<string,object>{{"state",name}};
    }
    static int Main(){
        var fx=new PriceSync(null);
        var local=SyncHash.Owner("sample-user","sample-account");
        var row=new SyncRow{Id=Id,Scope=local};
        var old=new SyncRow{Id=B,Scope=""};
        var account=new SyncAccount{origin="https://test.private.chatgpt.site",name="Sample",owner=local,
            deviceKey=SyncHash.RandomDevice(),service=new string('X',32),text=true,approved=SyncHash.Of(old.PublicId)};
        Test(account.Valid()&&account.Id.Length==64,"valid configuration");
        foreach(string url in new[]{"http://archive.chatgpt.site","https://test.chatgpt.site/else","https://test.chatgpt.site.other","https://other.invalid","https://test.chatgpt.site:8123","https://user@test.chatgpt.site","https://test.chatgpt.site?param"})
            Test(!SyncAccount.IsSite(url),"reject invalid origin");
        var registered=new HashSet<string>{old.PublicId};
        Test(row.Allowed(account,registered)&&old.Allowed(account,registered),"account and listed legacy records");
        Test(!old.Allowed(account,new HashSet<string>()),"unbound and unapproved excluded");
        Test(!new SyncRow{Id=B,Scope=SyncHash.Owner("other","other")}.Allowed(account,registered),"other account denied even if listed");
        Test(SyncHash.Thread(Id)==SyncHash.Thread(Id.ToUpperInvariant()),"stable thread identity");
        string hidden=TranscriptFilter.Clean("password=OMIT1\napi_key: OMIT2\nBearer "+new string('x',40)+"\ndata:image/png;base64,OMIT3\n![example](C:/test.png)");
        Test(!hidden.Contains("OMIT")&&!hidden.Contains("test.png")&&!hidden.Contains(new string('x',30)),"credential and attachment filtering");
        Test(TranscriptFilter.Clean("<environment_context>OMIT_ENV</environment_context>")=="","ignore environment");
        Test(TranscriptFilter.Clean("# Files mentioned by the user:\nOMIT_FILE\n## My request:\nhello")=="hello","strip file boilerplate");
        Test(TranscriptFilter.Clean("<send_user_message_question_reply>[{\"answer\":\"visible\"}]</send_user_message_question_reply>")=="visible","visible answer");
        string file=Path.Combine(Path.GetTempPath(),"rollout-example-"+Guid.NewGuid().ToString("D")+".jsonl");
        try{
            row.Path=file;
            var session=Record(0,"session_meta",new{id=Id,source="vscode",base_instructions="OMIT_INSTRUCTIONS",creator_user_id="OMIT_USER"});
            string first=session+Record(0,"event_msg",new{type="task_started",turn_id="a"})+Message(0,"user","visible question")
                +Message(0,"system","OMIT_SYSTEM")+Message(0,"developer","OMIT_DEV")
                +Message(1,"assistant","OMIT_PROGRESS","commentary")+Record(1,"response_item",new{type="function_call_output",output="OMIT_TOOL"+new string('k',90000)})
                +Count(2,1)+Count(2,1)+Message(2,"assistant","visible reply","final_answer");
            File.WriteAllText(file,first,utf);
            var pending=new SyncPass(account,registered,body=>State("pending"));
            Test(pending.Run(()=>{throw new Exception("No local scan before grant");},fx.Prices,FxRate.USD,"standard",()=>false)=="pending","gate before scan");
            int hello=0,uploads=0;string lastBody="";bool fail=false;
            Func<byte[],IDictionary<string,object>> sender=body=>{
                string text=utf.GetString(body);
                var obj=Wire.Json(text);
                if(Wire.Str(obj,"action")=="hello"){
                    hello++;var ack=State("active");ack["v"]=1;ack["code"]=account.Id.Substring(0,10);return ack;
                }
                if(fail)throw new IOException("offline");
                uploads++;lastBody=text;return State("ok");
            };
            var sync=new SyncPass(account,registered,sender);
            var sessions=new List<SyncRow>{row};
            Func<string> run=()=>sync.Run(()=>sessions,fx.Prices,fx.Exchange.Get("CNY"),"standard",()=>false);
            Test(run()=="ok"&&hello==1&&uploads==1,"first upload");
            Test(!lastBody.Contains("OMIT")&&!lastBody.Contains(Id)&&!lastBody.Contains(file)&&!lastBody.Contains(account.service)&&!lastBody.Contains(account.deviceKey),"no raw paths, IDs, private data or credentials");
            Test(lastBody.Contains("visible question")&&lastBody.Contains("visible reply"),"only visible messages");
            var result=Wire.Sub(Wire.Json(lastBody),"stats");
            Test(Wire.Num(result,"tokens")==1000&&Wire.Num(result,"calls")==1,"no duplicate charges");
            Test(run()=="ok"&&uploads==1,"unchanged logs not re-sent");
            File.AppendAllText(file,Count(7,2),utf);
            fail=true;bool failed=false;
            try{run();}catch(IOException){failed=true;}
            fail=false;
            Test(failed&&run()=="ok"&&uploads==2,"offline retry");
            Test(!lastBody.Contains("visible question")&&lastBody.Contains("\"messages\":null"),"usage-only delta");
            result=Wire.Sub(Wire.Json(lastBody),"stats");
            var buckets=(object[])result["rows"];
            Test(Wire.Num(result,"tokens")==2000&&buckets.Length==2,"UTC+8 midnight rollover");
            var group=buckets[0] as IDictionary<string,object>;
            Test(Wire.Num(group,"cached")==600&&Wire.Num(group,"timed")==200&&Wire.Num(group,"ms")==2000,"speed and cache totals");
            string next=Message(8,"user","another visible question");
            File.AppendAllText(file,next.Substring(0,15),utf);run();
            Test(uploads==2,"uncommitted line excluded");
            File.AppendAllText(file,next.Substring(15),utf);run();
            Test(uploads==3&&lastBody.Contains("another visible question"),"incremental complete line");
            row.Archived=true;run();
            Test(uploads==4&&lastBody.Contains("\"archived\":true"),"archive change");
            var all=SyncPair.Prepare(new PairInput{url=account.origin,name="Account test",mode="usage-only",authorization=account.service,
                threadIds=new[]{Id,B},anchor=Id},new List<SyncRow>{row,old},null,out hidden);
            Test(!all.text&&all.owner==local&&hidden==old.PublicId,"local scope provisioning");
            account.text=false;
            var only=new SyncPass(account,registered,sender);only.Run(()=>sessions,fx.Prices,fx.Exchange.Get("CNY"),"standard",()=>false);
            Test(!lastBody.Contains("question")&&lastBody.Contains("\"messages\":null"),"user can omit text");
            Test(only.Run(()=>sessions,fx.Prices,FxRate.USD,"standard",()=>true)=="paused","pause stops before upload");
            Test(new SyncPass(account,registered,b=>State("revoked")).Run(()=>sessions,fx.Prices,FxRate.USD,"standard",()=>false)=="revoked","revoked device");
            var imageRow=Record(1,"response_item",new{type="message",role="user",content=new object[]{
                new{type="input_text",text="before image"},
                new{type="input_image",image_url="data:image/png;base64,"+new string('A',200000)},
                new{type="input_text",text="after image"},
                new{type="input_image",image_url="data:image/png;base64,"+new string('B',130000)}}});
            File.WriteAllText(file,session+imageRow+Count(2,1),utf);
            var img=new SyncTranscript(file,Id);img.Read(()=>false);
            Test(img.Verified&&img.Visible().Count==1&&img.Visible()[0].text=="before image\nafter image","keep adjacent messages while streaming past images");
            var numbers=new SyncTranscript(file,Id,false);numbers.Read(()=>false);
            Test(numbers.Visible().Count==0&&numbers.Metrics.Calls==1,"usage-only reader does not retain questions");
        }finally{if(File.Exists(file))File.Delete(file);}
        Console.WriteLine("Sync tests: "+(checks-errors)+"/"+checks);
        return errors==0?0:1;
    }
}
