using System;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;

namespace CodexTokenMeter {
    internal sealed class SyncMenu : IDisposable {
        readonly ToolStripMenuItem root=new ToolStripMenuItem();
        readonly BillingSettings billing;
        readonly PriceSync prices;
        readonly EventWaitHandle reload;
        SyncService service;
        SyncAccount account;
        bool problem;
        int disposed;
        internal SyncMenu(ContextMenuStrip menu,PriceSync source,BillingSettings settings){
            billing=settings;prices=source;
            reload=new EventWaitHandle(false,EventResetMode.AutoReset,Program.Name+"RecallReload");
            menu.Items.Add(root);Reload();
        }
        internal static void Signal(){
            try{using(var e=EventWaitHandle.OpenExisting(Program.Name+"RecallReload"))e.Set();}
            catch(WaitHandleCannotBeOpenedException){}catch(UnauthorizedAccessException){}
        }
        internal void Check(){if(reload.WaitOne(0))Reload();}
        internal void TurnFinished(){if(service!=null&&service.State=="ok")service.Request();}
        void Stop(){if(service!=null)service.Dispose();service=null;}
        void Reload(){
            Stop();account=null;problem=false;
            try{
                account=SyncVault.Read();
                if(account!=null&&!account.paused)service=new SyncService(account,prices,billing);
            }catch{problem=true;}
        }
        void Save(bool pause,bool includeText){
            Stop();
            try{
                account.paused=pause;account.text=includeText;SyncVault.Save(account);Reload();
            }catch{problem=true;}
        }
        void Item(string text,Action action=null){
            if(action==null)root.DropDownItems.Add(new ToolStripLabel(text));
            else root.DropDownItems.Add(text,null,delegate{action();});
        }
        void Open(string url){
            try{Process.Start(new ProcessStartInfo{FileName=url,UseShellExecute=true});}catch{}
        }
        void Disconnect(UiText t){
            if(MessageBox.Show(t.T("断开这台电脑并清除本机连接凭据？已上传的副本仍保留在你的站点中。","Disconnect this PC and remove its saved connection? Existing site copies will be kept."),
                t.T("断开拾录","Disconnect private sync"),MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK)return;
            Stop();
            try{SyncVault.Remove();account.ResetList();Reload();}catch{problem=true;}
        }
        string Status(UiText t){
            if(problem)return t.T("凭据不可用","Connection unavailable");
            if(account==null)return t.T("未连接","Not connected");
            if(account.paused)return t.T("已暂停","Paused");
            switch(service==null?"":service.State){
                case "ok":return t.T("已同步","Synced");
                case "restricted":return t.T("有未授权会话","Some chats excluded");
                case "warning":return t.T("部分记录待检查","Review skipped records");
                case "pending":return t.T("请在站点确认","Approve on site");
                case "paused":return t.T("站点已暂停","Paused on site");
                case "revoked":return t.T("设备已撤销","Access revoked");
                case "denied":return t.T("请重新连接","Reconnect required");
                case "retry":return t.T("网络异常，稍后重试","Retrying later");
                case "starting":case "working":return t.T("正在同步","Syncing");
                default:return t.T("暂时无法同步","Sync unavailable");
            }
        }
        internal void Fill(UiText t){
            var items=root.DropDownItems;
            while(items.Count>0){var x=items[0];items.RemoveAt(0);x.Dispose();}
            root.Text=t.T("拾录同步","Private sync")+"  ·  "+Status(t);
            if(account==null){
                Item(t.T("连接前不会上传会话和用量","No chat or usage uploads until paired."));
                Item(t.T("查看连接说明","Connection guide"),()=>Open("https://github.com/MARLBCM/codex-token-meter#recall"));
                return;
            }
            Item(account.name+"  ·  "+account.Id.Substring(0,10));
            if(service!=null&&service.Last!=DateTime.MinValue){
                Item(t.T("最近检查  ","Last check  ")+service.Last.ToLocalTime().ToString("MM-dd HH:mm:ss"));
                Item(t.T("已检查 ","Checked ")+service.Sent+t.T(" 条 · 跳过 "," chats · skipped ")+service.Skipped+t.T(" · 提醒 "," · warnings ")+service.Warnings);
            }
            if(account.owner=="")Item(t.T("仅同步授权清单中的旧会话","Only explicitly approved chats are included."));
            Item(t.T("打开用量统计","Open usage dashboard"),()=>Open(account.origin+"/?view=usage"));
            Item(t.T("管理设备","Manage devices"),()=>Open(account.origin+"/?view=devices"));
            if(service!=null&&service.State!="revoked")Item(t.T("立即同步","Sync now"),()=>{if(service!=null)service.Request(true);});
            items.Add(new ToolStripSeparator());
            Item(account.paused?t.T("恢复本机同步","Resume on this PC"):t.T("暂停本机同步","Pause on this PC"),()=>Save(!account.paused,account.text));
            var include=new ToolStripMenuItem(t.T("同步可见问答","Include visible Q&A")){Checked=account.text};
            include.Click+=delegate{
                if(!account.text&&MessageBox.Show(t.T("允许上传普通及归档会话中的问题和正式回答？不含附件、工具输出和登录配置。","Sync visible questions and final replies in regular and archived chats? Attachments, tool outputs and login settings are excluded."),
                    "Codex Token Meter",MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK)return;
                Save(account.paused,!account.text);
            };
            items.Add(include);
            Item(t.T("断开这台电脑","Disconnect this PC"),()=>Disconnect(t));
        }
        public void Dispose(){if(Interlocked.Exchange(ref disposed,1)!=0)return;Stop();reload.Dispose();}
    }
}
