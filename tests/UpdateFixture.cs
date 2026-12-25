using System;
using System.IO;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Net;
using System.Diagnostics;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using CodexTokenMeter;

// Used only by Test-Update.ps1 with a fresh ephemeral public test key. Never
// loads user settings, opens Codex, reads a credential or contacts a network.
class UpdateFixture {
    static readonly string Root=Path.GetDirectoryName(Application.ExecutablePath);
    static int checks;
    static void Check(bool valid,string name){checks++;if(!valid)throw new Exception(name);}
    static void Reject(Action a,string name){
        bool rejected=false;try{a();}catch{rejected=true;}
        Check(rejected,name);
    }
    static void Unit(byte[] manifest,byte[] binary){
        var release=UpdateRelease.Parse(manifest);
        Check(release.NewerThan(Program.Release),"upgrade");
        Check(!release.NewerThan(release.Version.ToString(3)),"no same-version install");
        Check(!release.NewerThan("65534.0.0"),"no downgrade");
        Check(UpdateRelease.ParseVersion("1.10.0")>UpdateRelease.ParseVersion("1.9.99"),"numeric version order");
        foreach(string bad in new[]{"1.0","0.9.3-beta","V1.2.0","1.0.0.1","01.0.1","1.2.65535","-1.0.1","1.2.3\n",""}){
            Reject(()=>UpdateRelease.ParseVersion(bad),"invalid version");
        }
        var js=new JavaScriptSerializer();
        foreach(string key in new[]{"signature","sha256","helperSha256","version","file","repository","format","size","command"}){
            var altered=Wire.Json(Encoding.UTF8.GetString(manifest));
            if(key=="size")altered[key]=binary.Length+1;
            else if(key=="signature")altered[key]=Convert.ToBase64String(new byte[384]);
            else if(key=="sha256"||key=="helperSha256")altered[key]=new string('a',64);
            else if(key=="version")altered[key]="17.0.0";
            else altered[key]="unexpected";
            Reject(()=>UpdateRelease.Parse(Encoding.UTF8.GetBytes(js.Serialize(altered))),"reject "+key);
        }
        Reject(()=>UpdateRelease.Parse(new byte[9000]),"manifest too long");
        Reject(()=>UpdateRelease.Parse(new byte[0]),"missing manifest");
        Reject(()=>release.VerifyBytes(new byte[10]),"truncated payload");
        byte[] corrupt=(byte[])binary.Clone();corrupt[corrupt.Length/2]^=1;
        Reject(()=>release.VerifyBytes(corrupt),"modified byte");
        release.VerifyBytes(binary);
        Check(ReleaseSource.Allowed(new Uri(UpdateRelease.Latest),UpdateRelease.Latest),"GitHub manifest");
        Check(ReleaseSource.Allowed(new Uri(release.Url),release.Url),"pinned download");
        Check(ReleaseSource.Allowed(new Uri("https://release-assets.githubusercontent.com/a?b=c"),release.Url),"asset host");
        foreach(string bad in new[]{"http://github.com/fake","https://example.org/other","https://github.com/other/repo/releases/download/v1.0.0/CodexTokenMeter.exe",
                "https://github.com.example.invalid/","https://user@release-assets.githubusercontent.com/a","https://objects.githubusercontent.com:9999/other"}){
            Check(!ReleaseSource.Allowed(new Uri(bad),release.Url),"untrusted redirect");
        }
        Reject(()=>ReleaseSource.ReadBounded(new MemoryStream(new byte[66]),65,()=>false),"long response");
        Reject(()=>ReleaseSource.ReadBounded(new MemoryStream(new byte[2]),2,()=>true),"cancelled");
        Check(ReleaseSource.ReadBounded(new MemoryStream(new byte[2]),2,()=>false).Length==2,"bounded response");
        string path=Application.ExecutablePath;
        bool fetched=false;
        var same=UpdateCheck.Run(release.Version.ToString(3),path,()=>manifest,m=>{fetched=true;return binary;});
        Check(!fetched&&same.Result=="current"&&same.Staged==null,"no download if current");
        var network=UpdateCheck.Run(Program.Release,path,()=>{throw new WebException();},m=>binary);
        Check(network.Result=="network"&&network.Staged==null,"offline safety");
        string before=UpdateRelease.FileHash(path);
        var invalid=UpdateCheck.Run(Program.Release,path,()=>manifest,m=>corrupt);
        Check(invalid.Staged==null&&invalid.Result=="rejected"&&UpdateRelease.FileHash(path)==before,"failed validation keeps previous program");
        Reject(()=>new UpdateFiles(Root,".."),"transaction identifier");
        Check(UpdateState.Enabled(Root),"enabled by default");
        Check(UpdateState.Enable(Root,false)&&!UpdateState.Enabled(Root),"opt out");
        Check(UpdateState.Enable(Root,true)&&UpdateState.Enabled(Root),"opt in");
        var now=DateTime.UtcNow;
        var passed=new UpdateState(now,"current","");
        Check(!passed.Due(now.AddMinutes(59))&&passed.Due(now.AddMinutes(60)),"hourly interval");
        var failed=new UpdateState(now,"rolledback",release.Tag);
        Check(!failed.Due(now.AddHours(23))&&failed.Due(now.AddDays(1)),"rollback cooldown");
        var retry=new UpdateState(now,"network","");
        Check(!retry.Due(now.AddMinutes(14))&&retry.Due(now.AddMinutes(15)),"network retry");
        var staged=UpdateCheck.Run(Program.Release,path,()=>manifest,m=>binary);
        Check(staged.Result=="ready"&&staged.Staged!=null,"stage");
        File.WriteAllBytes(staged.Staged.Candidate,corrupt);
        Reject(()=>staged.Staged.Verify(Program.Release),"recheck before replace");
        Check(UpdateRelease.FileHash(path)==before,"verified rollback anchor");
        staged.Discard();
        File.WriteAllText(Path.Combine(Root,"checks.txt"),checks.ToString());
    }
    static int Main(string[] args){
        try{
            if(args.Length==3&&args[0]=="--apply-update")return UpdateInstaller.Apply(args[1],args[2]);
            if(args.Length==3&&args[0]=="--updated"){
                if(args[2]!="5")return 32;
                if(File.Exists(Path.Combine(Root,"simulate-crash")))return 33;
                UpdateInstaller.SignalHealthy(args[1]);
                Thread.Sleep(1600);return 0;
            }
            if(args.Length==2&&args[0]=="--recovered"&&args[1]=="5"){
                File.WriteAllText(Path.Combine(Root,"restored.txt"),Program.Release);
                return 0;
            }
            if(args.Length!=1||args[0]!="--fixture")return 2;
            var folder=Path.Combine(Root,"offer");
            var manifest=File.ReadAllBytes(Path.Combine(folder,"update.json"));
            var binary=File.ReadAllBytes(Path.Combine(folder,UpdateRelease.FileName));
            Unit(manifest,binary);
            var check=UpdateCheck.Run(Program.Release,Application.ExecutablePath,()=>manifest,m=>binary);
            if(check.Staged==null)return 3;
            using(var handoff=new UpdateHandoff(check.Staged,5)){
                while(!handoff.Failed){
                    if(handoff.Commit())return 0;
                    Thread.Sleep(25);
                }
            }
            return 4;
        }catch(Exception e){
            File.WriteAllText(Path.Combine(Root,"fixture-error.txt"),e.GetType().Name+" "+e.Message);return 5;
        }
    }
}
