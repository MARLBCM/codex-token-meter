using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace CodexTokenMeter {
    internal enum LanguageMode { Auto, Chinese, English }

    // The visible permission label determines the host language. A display
    // override never changes which labels the locator accepts.
    internal sealed class LanguageSettings {
        readonly string path;
        bool hostEnglish;
        internal LanguageMode Mode { get; private set; }
        internal UiText Text {
            get { return UiText.For(Mode==LanguageMode.Auto ? hostEnglish : Mode==LanguageMode.English); }
        }

        internal static LanguageSettings ForUser(){
            string folder=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string file=String.IsNullOrEmpty(folder) ? null : Path.Combine(folder,"CodexTokenMeter","language.txt");
            return new LanguageSettings(file,CultureInfo.CurrentUICulture);
        }
        internal LanguageSettings(string file,CultureInfo fallback){
            path=file;
            hostEnglish=!String.Equals(fallback.TwoLetterISOLanguageName,"zh",StringComparison.OrdinalIgnoreCase);
            Mode=LanguageMode.Auto;
            if(String.IsNullOrEmpty(path))return;
            try {
                var info=new FileInfo(path);
                if(!info.Exists || info.Length>32)return;
                string value=File.ReadAllText(path,Encoding.UTF8).Trim();
                if(value=="en")Mode=LanguageMode.English;
                else if(value=="zh-CN")Mode=LanguageMode.Chinese;
            } catch(IOException){} catch(UnauthorizedAccessException){} catch(System.Security.SecurityException){}
        }
        internal bool Observe(Anchor anchor){
            if(anchor==null || hostEnglish==anchor.English)return false;
            hostEnglish=anchor.English;
            return Mode==LanguageMode.Auto;
        }
        internal bool Choose(LanguageMode mode) {
            Mode=mode;
            if(String.IsNullOrEmpty(path))return false;
            string value=mode==LanguageMode.English?"en":mode==LanguageMode.Chinese?"zh-CN":"auto";
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path,value,new UTF8Encoding(false));
                return true;
            } catch(IOException){} catch(UnauthorizedAccessException){} catch(System.Security.SecurityException){}
            return false;
        }
    }

    // All user-facing strings live here. A running widget can change languages
    // without restarting readers, losing its samples, or resetting the current turn.
    internal sealed class UiText {
        internal static readonly UiText Chinese=new UiText(false), English=new UiText(true);
        internal static UiText For(bool english){return english?English:Chinese;}
        internal string T(string zh,string en){return IsEnglish?en:zh;}
        internal readonly bool IsEnglish;
        internal readonly string Font,FullAccess,AverageShort,Title,WindowTitle,Waiting,Running,Idle;
        internal readonly string CurrentRate,SessionRate,Weighted,OpenChat,NoUpdates;
        internal readonly string MenuDetails,Compact,TurnOnly,Pause,Language,Automatic,License,Exit;
        internal readonly string LaunchFailed,SaveFailed,TooltipWaiting,Recent;
        UiText(bool en) {
            IsEnglish=en;
            Font=en?"Segoe UI":"Microsoft YaHei UI";
            FullAccess=en?"Full access":"完全访问";
            AverageShort=en?"avg":"均速";
            Title=en?"Codex usage":"Codex 用量";
            WindowTitle=en?"Codex · Usage details":"Codex · 用量明细";
            Waiting=en?"Waiting for a chat":"等待本地会话";
            Running=en?"Generating":"生成中";
            Idle=en?"Idle":"空闲";
            CurrentRate=en?"Output rate":"当前输出速度";
            SessionRate=en?"Session average":"会话平均速度";
            Weighted=en?"Time-weighted average":"均速按生成时间加权";
            OpenChat=en?"Open a local Codex chat":"打开本地 Codex 会话后显示";
            NoUpdates=en?"No data yet":"等待更新";
            MenuDetails=en?"Usage details":"查看用量明细";
            Compact=en?"Compact view":"紧凑显示";
            TurnOnly=en?"This turn only  Δ":"只显示本轮用量  Δ";
            Pause=en?"Pause overlay":"暂停显示";
            Language=en?"Language / 语言":"语言 / Language";
            Automatic=en?"Follow Codex":"跟随 Codex";
            License=en?"View license":"查看许可证";
            Exit=en?"Exit meter":"退出计量器";
            LaunchFailed=en?"Could not open Codex. Check that the ChatGPT or Codex desktop app is installed.":"未能打开 Windows 中的 Codex 桌面应用。请检查 ChatGPT / Codex 是否仍已安装。";
            SaveFailed=en?"Could not save the language preference. It will apply until the meter exits.":"无法保存语言偏好，本次运行期间仍会使用所选语言。";
            TooltipWaiting=en?"Waiting for a local Codex chat":"等待本地 Codex 会话";
            Recent=en?"Output":"最近输出";
        }
        internal string State(Usage u){return !u.Local?Waiting:u.Running?Running:Idle;}
        internal string[] Names(string percent){
            return IsEnglish
                ?new[]{"Session tokens","Input","Cached input"+percent,"Output","Reasoning","This turn","Last call / context limit"}
                :new[]{"会话累计  tokens","输入","其中缓存命中"+percent,"输出","其中推理","本轮累计","最近调用 / 上下文上限"};
        }
        internal string Updated(DateTime last){
            if(last==DateTime.MinValue)return NoUpdates;
            string t=last.ToLocalTime().ToString("HH:mm:ss",CultureInfo.InvariantCulture);
            return IsEnglish?"Updated "+t:t+" 更新";
        }
        internal string Tooltip(Usage u,DateTime now){
            return u.Local?"Codex  ·  "+Texts.Number(u.Total)+" tokens\n"+Recent+"  "+Texts.Rate(u.Speed(now),false)+" t/s"
                          :"Codex Token Meter\n"+TooltipWaiting;
        }
    }
}
