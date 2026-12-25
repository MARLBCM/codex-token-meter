using System;
using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace CodexTokenMeter {
    // All paths are derived locally. The download cannot select a destination,
    // a command line, or anything outside this copy of Codex Token Meter.
    internal sealed class UpdateFiles {
        internal const string Prefix=".ctm-update-";
        internal readonly string Root,Id,DirectoryName,Target,Candidate,Backup,Manifest,Runner,Complete;
        internal UpdateFiles(string root,string id){
            Guid guid;
            if(!Guid.TryParseExact(id,"N",out guid)||guid.ToString("N")!=id)throw new InvalidDataException();
            Root=Path.GetFullPath(root);
            Id=id;DirectoryName=Path.Combine(Root,Prefix+id);
            Target=Path.Combine(Root,UpdateRelease.FileName);
            Candidate=Path.Combine(DirectoryName,UpdateRelease.FileName);
            Backup=Path.Combine(DirectoryName,"previous.bin");
            Manifest=Path.Combine(DirectoryName,"update.json");
            Runner=Path.Combine(DirectoryName,"UpdateRunner.exe");
            Complete=Path.Combine(DirectoryName,"complete");
        }
        internal string Event(string purpose){return Program.Name+"Update."+Id+"."+purpose;}
        internal static bool IsLocalFile(string path){
            return File.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;
        }
        internal static bool Supported(string path){
            string full=Path.GetFullPath(path);
            if(!String.Equals(Path.GetFileName(full),UpdateRelease.FileName,StringComparison.OrdinalIgnoreCase)
                ||full.StartsWith(@"\\",StringComparison.Ordinal)||!IsLocalFile(full))return false;
            if(new DriveInfo(Path.GetPathRoot(full)).DriveType!=DriveType.Fixed)return false;
            if((File.GetAttributes(full)&FileAttributes.ReadOnly)!=0)return false;
            if((File.GetAttributes(Path.GetDirectoryName(full))&FileAttributes.ReparsePoint)!=0)return false;
            using(var identity=WindowsIdentity.GetCurrent()){
                if(new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))return false;
            }
            return true;
        }
        internal void CheckLocation(){
            if(!Supported(Target)||!Directory.Exists(DirectoryName)||(File.GetAttributes(DirectoryName)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("Use a writable local installation.");
        }
        internal static void NewFile(string path,byte[] content){
            using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                file.Write(content,0,content.Length);file.Flush(true);
            }
        }
        internal void Stage(byte[] manifest,byte[] body,UpdateRelease release){
            release.VerifyBytes(body);
            if(Directory.Exists(DirectoryName)||!Supported(Target))throw new IOException();
            Directory.CreateDirectory(DirectoryName);
            CheckLocation();
            NewFile(Manifest,manifest);NewFile(Candidate,body);
            release.VerifyFile(Candidate);
            // The helper is a copy of the installed, already running program.
            File.Copy(Target,Runner,false);
            if(!IsLocalFile(Runner)||UpdateRelease.FileHash(Runner)!=UpdateRelease.FileHash(Target))throw new IOException();
        }
        internal UpdateRelease Verify(string current){
            CheckLocation();
            if(!IsLocalFile(Manifest)||new FileInfo(Manifest).Length>UpdateRelease.MaxManifest||File.Exists(Backup))
                throw new InvalidDataException();
            var release=UpdateRelease.Parse(File.ReadAllBytes(Manifest));
            if(!release.NewerThan(current))throw new InvalidDataException("Non-upgrade.");
            release.VerifyFile(Candidate);return release;
        }
        internal void Swap(UpdateRelease release,string oldHash){
            CheckLocation();
            release.VerifyFile(Candidate);
            if(File.Exists(Backup)||UpdateRelease.FileHash(Target)!=oldHash)throw new IOException();
            File.Replace(Candidate,Target,Backup);
        }
        internal void Restore(string oldHash){
            CheckLocation();
            if(!IsLocalFile(Backup)||UpdateRelease.FileHash(Backup)!=oldHash)throw new IOException("Backup unavailable.");
            File.Replace(Backup,Target,null);
            if(UpdateRelease.FileHash(Target)!=oldHash)throw new IOException();
        }
        internal void Finish(){
            try{
                if(Directory.Exists(DirectoryName)&&(File.GetAttributes(DirectoryName)&FileAttributes.ReparsePoint)==0&&!File.Exists(Complete))
                    NewFile(Complete,new byte[]{1});
            }catch{}
        }
        internal void Clean(){
            try{
                if(!Directory.Exists(DirectoryName)||(File.GetAttributes(DirectoryName)&FileAttributes.ReparsePoint)!=0||!IsLocalFile(Complete))return;
                // Never delete unrelated files or recurse through a directory.
                foreach(string path in new[]{Runner,Candidate,Manifest,Backup})if(IsLocalFile(path))File.Delete(path);
                if(Directory.GetFileSystemEntries(DirectoryName).Length==1){
                    File.Delete(Complete);Directory.Delete(DirectoryName,false);
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        internal static void CleanFinished(string current){
            try{
                if(!Supported(current))return;
                string root=Path.GetDirectoryName(current);
                foreach(string dir in Directory.EnumerateDirectories(root,Prefix+"*")){
                    var name=Path.GetFileName(dir);
                    Guid id;
                    if(!name.StartsWith(Prefix,StringComparison.Ordinal)||!Guid.TryParseExact(name.Substring(Prefix.Length),"N",out id))continue;
                    var files=new UpdateFiles(root,id.ToString("N"));
                    if(IsLocalFile(files.Complete))files.Clean();
                }
            }catch{}
        }
    }

    internal sealed class UpdateHandoff : IDisposable {
        readonly EventWaitHandle ready,commit;
        readonly Process helper;
        readonly Stopwatch age=Stopwatch.StartNew();
        internal UpdateHandoff(UpdateFiles files,int viewFlags){
            if(viewFlags<0||viewFlags>7)throw new ArgumentOutOfRangeException("viewFlags");
            ready=new EventWaitHandle(false,EventResetMode.ManualReset,files.Event("ready"));
            commit=new EventWaitHandle(false,EventResetMode.ManualReset,files.Event("commit"));
            try{
                int pid;using(var self=Process.GetCurrentProcess())pid=self.Id;
                helper=Launch(files.Runner,"--apply-update "+pid.ToString(CultureInfo.InvariantCulture)+" "+viewFlags.ToString(CultureInfo.InvariantCulture));
                if(helper==null)throw new IOException();
            }catch{ready.Dispose();commit.Dispose();throw;}
        }
        internal static Process Launch(string file,string args){
            return Process.Start(new ProcessStartInfo{FileName=file,Arguments=args,WorkingDirectory=Path.GetDirectoryName(file),
                UseShellExecute=false,WindowStyle=ProcessWindowStyle.Hidden});
        }
        internal bool Failed {get{return helper.HasExited||age.ElapsedMilliseconds>14000;}}
        internal bool Commit(){
            if(!ready.WaitOne(0)||helper.HasExited)return false;
            commit.Set();return true;
        }
        public void Dispose(){ready.Dispose();commit.Dispose();helper.Dispose();}
    }

    internal static class UpdateInstaller {
        internal static bool Layout(string value,out int flags){
            flags=0;
            if(value==null||value.Length!=1||value[0]<'0'||value[0]>'7')return false;
            flags=value[0]-'0';return true;
        }
        internal static void SignalHealthy(string id){
            try{
                var files=new UpdateFiles(Path.GetDirectoryName(Application.ExecutablePath),id);
                using(var done=EventWaitHandle.OpenExisting(files.Event("healthy")))done.Set();
            }catch(WaitHandleCannotBeOpenedException){}catch(UnauthorizedAccessException){}catch(InvalidDataException){}
        }
        static bool HostOpen(){
#if METER_UPDATE_FIXTURE
            return true;
#else
            return new DesktopWindows().Read()==Presence.Open;
#endif
        }
        static bool StartAndCheck(UpdateFiles files,UpdateRelease release,string flags){
            using(var healthy=new EventWaitHandle(false,EventResetMode.ManualReset,files.Event("healthy")))
            using(var locked=new FileStream(files.Target,FileMode.Open,FileAccess.Read,FileShare.Read)){
                release.VerifyFile(files.Target);
                using(var child=UpdateHandoff.Launch(files.Target,"--updated "+files.Id+" "+flags)){
                    if(child==null)return false;
                    var timer=Stopwatch.StartNew();
                    while(timer.ElapsedMilliseconds<20000){
                        if(child.HasExited)return false;
                        if(healthy.WaitOne(125))return !child.WaitForExit(1200);
                    }
                    // This handle is the exact meter process just created. No
                    // desktop host or other process is ever stopped here.
                    if(!child.HasExited){child.Kill();child.WaitForExit(5000);}
                    return false;
                }
            }
        }
        internal static int Apply(string parentText,string flags){
            int layout;
            if(!Layout(flags,out layout))return 10;
            UpdateFiles files=null;bool committed=false,replaced=false;
            string oldHash=null;UpdateRelease release=null;
            try{
                int pid;
                if(!Int32.TryParse(parentText,NumberStyles.None,CultureInfo.InvariantCulture,out pid)||pid<=0)return 11;
                string here=Application.ExecutablePath;
                string dir=Path.GetDirectoryName(here),name=Path.GetFileName(dir);
                if(!name.StartsWith(UpdateFiles.Prefix,StringComparison.Ordinal))return 12;
                files=new UpdateFiles(Path.GetDirectoryName(dir),name.Substring(UpdateFiles.Prefix.Length));
                if(!String.Equals(files.Runner,here,StringComparison.OrdinalIgnoreCase))return 13;
                using(var parent=Process.GetProcessById(pid))
                using(var ready=EventWaitHandle.OpenExisting(files.Event("ready")))
                using(var commit=EventWaitHandle.OpenExisting(files.Event("commit"))){
                    if(!String.Equals(parent.MainModule.FileName,files.Target,StringComparison.OrdinalIgnoreCase))return 14;
                    oldHash=UpdateRelease.FileHash(here);
                    if(oldHash!=UpdateRelease.FileHash(files.Target))return 15;
                    release=files.Verify(Program.Release);
                    ready.Set();
                    var wait=Stopwatch.StartNew();
                    while(!commit.WaitOne(100)){
                        if(wait.ElapsedMilliseconds>17000||parent.HasExited)return 16;
                    }
                    if(!parent.WaitForExit(15000))return 16;
                    committed=true;
                }
                // The parent has released its mutex and image file. Keep the
                // candidate and backup on the same volume as the installation.
                files.Swap(release,oldHash);replaced=true;
                if(!StartAndCheck(files,release,flags))throw new IOException("New meter did not become ready.");
                UpdateState.Record("installed",release.Tag);
                files.Finish();return 0;
            }catch{
                if(!committed)return 17;
                try{
                    if(replaced)files.Restore(oldHash);
                    if(!UpdateFiles.IsLocalFile(files.Target)||UpdateRelease.FileHash(files.Target)!=oldHash)return 18;
                    UpdateState.Record("rolledback",release.Tag);
                    files.Finish();
                    if(HostOpen())using(var restored=UpdateHandoff.Launch(files.Target,"--recovered "+flags)){}
                }catch{return 19;}
                return 20;
            }
        }
    }
}
