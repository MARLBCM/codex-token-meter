using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Security.Cryptography;

namespace CodexTokenMeter {
    internal sealed class UpdateState {
        internal readonly DateTime Time;
        internal readonly string Code,Tag;
#if METER_UPDATE_FIXTURE
        static readonly string Folder=Path.GetDirectoryName(Application.ExecutablePath);
        static string StatusFile{get{
            string root=Path.GetFileName(Folder).StartsWith(UpdateFiles.Prefix,StringComparison.Ordinal)?Path.GetDirectoryName(Folder):Folder;
            return Path.Combine(root,"fixture-status.txt");
        }}
#else
        static readonly string Folder=BillingSettings.Folder;
        static string StatusFile{get{return Path.Combine(Folder,"update-status.txt");}}
#endif
        internal UpdateState(DateTime at,string code,string tag){Time=at;Code=code;Tag=tag;}
        internal static bool Enabled(string folder){
            try{
                string path=Path.Combine(folder,"updates.txt");
                if(!File.Exists(path))return true;
                if(new FileInfo(path).Length>80)return false;
                return File.ReadAllText(path).Trim()=="auto=on";
            }catch{return false;}
        }
        internal static bool Enable(string folder,bool value){
            try{
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder,"updates.txt"),value?"auto=on\n":"auto=off\n",Encoding.ASCII);
                return true;
            }catch{return false;}
        }
        internal static UpdateState Read(){
            try{
                var f=new FileInfo(StatusFile);
                if(f.Exists&&f.Length<180){
                    string[] parts=File.ReadAllText(f.FullName).Trim().Split('|');
                    long ticks;
                    if(parts.Length==3&&Int64.TryParse(parts[0],NumberStyles.None,CultureInfo.InvariantCulture,out ticks)){
                        var at=new DateTime(ticks,DateTimeKind.Utc);
                        if(at<=DateTime.UtcNow.AddMinutes(1)&&parts[2].Length<24&&parts[1].Length<24)
                            return new UpdateState(at,parts[1],parts[2]);
                    }
                }
            }catch{}
            return new UpdateState(DateTime.MinValue,"idle","");
        }
        internal static UpdateState Record(string code,string tag){
            var now=DateTime.UtcNow;
            try{
                string path=StatusFile;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path,now.Ticks.ToString(CultureInfo.InvariantCulture)+"|"+code+"|"+tag,Encoding.ASCII);
            }catch{}
            return new UpdateState(now,code,tag);
        }
        internal bool Due(DateTime now){
            if(Time==DateTime.MinValue||Time>now.AddMinutes(1))return true;
            int minutes=Code=="rolledback"?1440:Code=="network"?15:60;
            return (now-Time).TotalMinutes>=minutes;
        }
    }

    internal sealed class UpdateCheck {
        internal string Result="network",Tag="";
        internal UpdateFiles Staged;
        internal static UpdateCheck Run(string current,string path,Func<byte[]> readManifest,Func<UpdateRelease,byte[]> download){
            var check=new UpdateCheck();
            try{
                byte[] json=readManifest();
                var release=UpdateRelease.Parse(json);
                check.Tag=release.Tag;
                if(!release.NewerThan(current)){check.Result="current";return check;}
                if(!UpdateFiles.Supported(path)){check.Result="manual";return check;}
                byte[] data=download(release);
                var files=new UpdateFiles(Path.GetDirectoryName(path),Guid.NewGuid().ToString("N"));
                try{
                    files.Stage(json,data,release);
                    files.Verify(current);
                }catch{files.Finish();files.Clean();throw;}
                check.Staged=files;check.Result="ready";
            }catch(WebException){check.Result="network";}
             catch(OperationCanceledException){check.Result="cancelled";}
             catch(UnauthorizedAccessException){check.Result="manual";}
             catch(InvalidDataException){check.Result="rejected";}
             catch(CryptographicException){check.Result="rejected";}
             catch(IOException){check.Result="manual";}
             catch(Exception){check.Result="rejected";}
            return check;
        }
        internal void Discard(){
            if(Staged!=null){Staged.Finish();Staged.Clean();Staged=null;}
        }
    }

    internal sealed class UpdateMenu : IDisposable {
        readonly ToolStripMenuItem root=new ToolStripMenuItem();
        readonly NotifyIcon tray;
        readonly Func<UiText> language;
        readonly bool offline;
        readonly object gate=new object();
        readonly string currentPath=Application.ExecutablePath;
        bool enabled,disposed,manual,handedOff,initialized;
        ReleaseSource source;
        UpdateCheck completed,waiting;
        UpdateHandoff handoff;
        UpdateState state=UpdateState.Read();
        long next;
        internal UpdateMenu(ContextMenuStrip menu,NotifyIcon icon,Func<UiText> texts,bool disabled){
            tray=icon;language=texts;offline=disabled;
            enabled=!offline&&UpdateState.Enabled(BillingSettings.Folder);
            menu.Items.Add(root);
        }
        string Describe(UiText t){
            if(waiting!=null)return t.T("准备安装 ","Preparing ")+waiting.Tag;
            if(source!=null)return t.T("正在检查并验证…","Checking and verifying…");
            switch(state.Code){
                case "current":return t.T("已是最新正式版","Up to date");
                case "installed":return t.T("已更新至 ","Updated to ")+state.Tag;
                case "network":return t.T("检查未完成，稍后重试","Check failed. Will retry.");
                case "rejected":return t.T("验证失败，已保留当前版本","Verification failed. Current version kept.");
                case "manual":return t.T("请使用可写的本地目录，或手动更新","Use a writable local folder or update manually.");
                case "rolledback":return t.T("更新未成功，已恢复旧版","Update failed. Previous version restored.");
                default:return t.T("尚未检查","Not checked yet");
            }
        }
        void Notify(bool problem){
            tray.ShowBalloonTip(3500,"Codex Token Meter",Describe(language()),problem?ToolTipIcon.Warning:ToolTipIcon.Info);
        }
        internal void Fill(){
            UiText t=language();
            root.Text=t.T("版本更新","Updates")+"  ·  v"+Program.Release;
            var items=root.DropDownItems;
            while(items.Count>0){var first=items[0];items.RemoveAt(0);first.Dispose();}
            items.Add(new ToolStripLabel(offline?t.T("本次运行已禁用更新","Updates disabled for this run"):Describe(t)));
            if(state.Time!=DateTime.MinValue)
                items.Add(new ToolStripLabel(t.T("最近检查  ","Last check  ")+state.Time.ToLocalTime().ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture)));
            items.Add(new ToolStripSeparator());
            var auto=new ToolStripMenuItem(t.T("自动检查并安装正式版","Automatically install stable releases")){Checked=enabled,Enabled=!offline};
            auto.Click+=delegate{
                bool change=!enabled;
                if(!UpdateState.Enable(BillingSettings.Folder,change)){
                    tray.ShowBalloonTip(3500,"Codex Token Meter",t.T("无法保存自动更新设置","Could not save the update preference"),ToolTipIcon.Warning);
                    return;
                }
                enabled=change;
                if(!enabled){
                    manual=false;
                    if(source!=null)source.Cancel();
                    if(waiting!=null)AbortHandoff();
                }else{initialized=true;next=0;Begin(false);}
            };
            items.Add(auto);
            var check=new ToolStripMenuItem(t.T("立即检查并更新","Check and install now")){Enabled=!offline&&source==null&&waiting==null};
            check.Click+=delegate{Begin(true);};items.Add(check);
            items.Add(t.T("查看发布说明","View release notes"),null,delegate{
                try{Process.Start(new ProcessStartInfo{FileName=UpdateRelease.Releases+"latest",UseShellExecute=true});}catch{}
            });
        }
        void Begin(bool explicitCheck){
            if(disposed||offline||source!=null||waiting!=null)return;
            manual=explicitCheck;
            var request=source=new ReleaseSource();
            ThreadPool.QueueUserWorkItem(delegate{
                var result=UpdateCheck.Run(Program.Release,currentPath,request.Manifest,request.Download);
                lock(gate){
                    if(disposed)result.Discard();
                    else completed=result;
                }
            });
        }
        void AbortHandoff(){
            if(handoff!=null){handoff.Dispose();handoff=null;}
            if(waiting!=null){waiting.Discard();waiting=null;}
        }
        // Called on the UI thread. All networking and hashing run off the UI.
        internal bool Tick(long now,bool defer,int viewFlags){
            if(disposed)return false;
            if(!initialized&&now>=6000){
                initialized=true;
                state=UpdateState.Read();
                ThreadPool.QueueUserWorkItem(delegate{UpdateFiles.CleanFinished(currentPath);});
                if(state.Time>DateTime.UtcNow.AddSeconds(-20)&&(state.Code=="installed"||state.Code=="rolledback"))Notify(state.Code=="rolledback");
            }
            if(!initialized&&!manual)return false;
            if(source!=null){
                UpdateCheck result;
                lock(gate){result=completed;completed=null;}
                if(result!=null){
                    source=null;
                    if(result.Result=="cancelled"||(!enabled&&!manual)){result.Discard();return false;}
                    if(result.Staged!=null)waiting=result;
                    else{
                        state=UpdateState.Record(result.Result,result.Tag);
                        if(manual)Notify(result.Result!="current");
                    }
                }
            }
            if(waiting!=null){
                try{
                    if(handoff==null){
                        if(defer)return false;
                        handoff=new UpdateHandoff(waiting.Staged,viewFlags);
                    }
                    if(handoff.Failed)throw new IOException();
                    if(!defer&&handoff.Commit()){handedOff=true;return true;}
                }catch{
                    state=UpdateState.Record("manual",waiting.Tag);AbortHandoff();
                    if(manual)Notify(true);
                }
            }
            if(enabled&&source==null&&waiting==null&&now>=next){
                next=now+30000;
                if(state.Due(DateTime.UtcNow))Begin(false);
            }
            return false;
        }
        public void Dispose(){
            lock(gate){
                if(disposed)return;disposed=true;
                if(completed!=null)completed.Discard();
            }
            if(source!=null)source.Cancel();
            if(handedOff){if(handoff!=null)handoff.Dispose();}
            else AbortHandoff();
        }
    }
}
