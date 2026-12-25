using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace CodexTokenMeter {
    internal static class Integration {
        // Resolve the desktop package at run time. Version-specific WindowsApps paths change on updates.
        internal const string AppId="OpenAI.Codex_2p2nqsd0c76g0!App";
        [ComImport,Guid("2E941141-7F97-4756-BA1D-9DECDE894A3D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IActivation {
            [PreserveSig] int ActivateApplication(
                [MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
                [MarshalAs(UnmanagedType.LPWStr)] string arguments,
                uint options,out uint processId);
        }
        internal static bool Activate(){
            object manager=null;
            try {
                Type cls=Type.GetTypeFromCLSID(new Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C"),true);
                manager=Activator.CreateInstance(cls);
                uint pid;
                int result=((IActivation)manager).ActivateApplication(AppId,null,0,out pid);
                if(result>=0)return true;
            } catch(COMException){}catch(InvalidCastException){}catch(TypeLoadException){}
            finally {if(manager!=null && Marshal.IsComObject(manager))Marshal.FinalReleaseComObject(manager);}
            try {
                using(Process.Start(new ProcessStartInfo {
                    FileName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),
                    Arguments=@"shell:AppsFolder\"+AppId, UseShellExecute=true,
                    WindowStyle=ProcessWindowStyle.Hidden
                }))return true;
            }catch{
                MessageBox.Show("未能打开 Windows 中的 Codex 桌面应用。请检查 ChatGPT / Codex 是否仍已安装。","Codex Token Meter",MessageBoxButtons.OK,MessageBoxIcon.Information);
                return false;
            }
        }

        // A background SessionStart hook must be short, silent and idempotent. It
        // never opens the app, changes trust settings, reads prompts or returns context.
        internal static int OnSession(){
            try {
                EventWaitHandle existing;
                if(EventWaitHandle.TryOpenExisting(Program.Name+"Recheck",out existing)){
                    using(existing){existing.Set();}
                    return 0;
                }
                var windows=new DesktopWindows();
                if(windows.Read()==Presence.Missing)return 0;
                using(Process.Start(new ProcessStartInfo {
                    FileName=Application.ExecutablePath,Arguments="--follow-codex",
                    WorkingDirectory=Path.GetDirectoryName(Application.ExecutablePath),
                    UseShellExecute=true,WindowStyle=ProcessWindowStyle.Hidden
                })){}
            }catch{}
            return 0;
        }
    }
}
