using System;
using System.Windows.Forms;
using System.Globalization;

namespace CodexTokenMeter {
    // Rebuild the two submenus only when the tray menu opens. Values and the
    // selected tier are sampled together, without polling from an open menu.
    internal sealed class BillingMenu {
        readonly ToolStripMenuItem currencies=new ToolStripMenuItem(),costs=new ToolStripMenuItem();
        readonly BillingSettings prefs;
        readonly PriceSync sync;
        readonly Action change,refresh;
        internal BillingMenu(ContextMenuStrip tray,BillingSettings settings,PriceSync source,Action apply,Action manual){
            prefs=settings;sync=source;change=apply;refresh=manual;
            tray.Items.Add(currencies);tray.Items.Add(costs);
        }
        static void Clear(ToolStripMenuItem root){
            var items=root.DropDownItems;
            while(items.Count>0){var item=items[0];items.RemoveAt(0);item.Dispose();}
        }
        static void Pick(ToolStripMenuItem root,string caption,bool active,Action click){
            var item=new ToolStripMenuItem(caption){Checked=active};
            item.Click+=delegate{click();};
            root.DropDownItems.Add(item);
        }
        static void Info(ToolStripMenuItem root,string caption){
            root.DropDownItems.Add(new ToolStripLabel(caption){TextAlign=System.Drawing.ContentAlignment.MiddleLeft});
        }
        void CurrencyItem(ToolStripMenuItem group,UiText t,Currency item){
            Pick(group,item.Name(t),prefs.PreferredCurrency==item.Code,delegate{prefs.PreferredCurrency=item.Code;change();});
        }
        void TierItem(ToolStripMenuItem group,string id,string caption){
            Pick(group,caption,prefs.PreferredTier==id,delegate{prefs.PreferredTier=id;change();});
        }
        internal void Fill(UiText t,Usage current){
            Clear(currencies);Clear(costs);
            string code=prefs.Unit(t);
            FxRate fx=sync.Exchange.Get(code);
            currencies.Text=t.T("显示货币","Currency")+"  ·  "+fx.Code;
            costs.Text=t.T("API 费用与价格","API costs and rates");
            Pick(currencies,t.T("跟随语言和地区","Language and region"),prefs.PreferredCurrency=="",delegate{prefs.PreferredCurrency="";change();});
            currencies.DropDownItems.Add(new ToolStripSeparator());
            var more=new ToolStripMenuItem(t.T("其他货币","More currencies"));
            for(int i=0;i<Currency.All.Length;i++)CurrencyItem(i<11?currencies:more,t,Currency.All[i]);
            currencies.DropDownItems.Add(more);

            Pick(costs,t.T("显示估算费用","Show estimated cost"),prefs.Show,delegate{prefs.Show=!prefs.Show;change();});
            var details=new ToolStripMenuItem(t.T("费用明细","Cost breakdown")+"  ·  "+CostDisplay.Amount(current,fx));
            costs.DropDownItems.Add(details);
            Bill b=current.Bill;
            Info(details,t.T("已计价 / 已记录请求","Priced / recorded calls")+"   "+CostDisplay.Count(b));
            Info(details,t.T("已计价的长上下文请求","Long calls priced")+"   "+b.LongCalls.ToString("N0",CultureInfo.InvariantCulture));
            Info(details,t.T("计价档位","Tier")+"   "+CostDisplay.TierLabel(t,b));
            details.DropDownItems.Add(new ToolStripSeparator());
            if(b.HasCost){
                Info(details,t.T("普通输入","Uncached input")+"   "+fx.Format(b.OrdinaryUsd));
                Info(details,t.T("缓存命中","Cache reads")+"   "+fx.Format(b.CachedUsd));
                Info(details,t.T("缓存写入","Cache writes")+"   "+fx.Format(b.WriteUsd));
                Info(details,t.T("输出（含推理）","Output incl. reasoning")+"   "+fx.Format(b.OutputUsd));
                Info(details,t.T("合计","Total")+"   "+CostDisplay.Amount(current,fx));
                if(code!="USD")Info(details,"USD   "+CostDisplay.Amount(current,FxRate.USD));
                if(b.AssumedRetention)Info(details,t.T("未注明时长的缓存写入按 30 分钟估算","Unknown cache write lifetime assumed to be 30 min"));
                if(b.Partial(current.Total))Info(details,t.T("* 部分记录没有可用报价","* Some usage could not be priced"));
            }else Info(details,t.T("暂无可用报价","No price available"));
            Info(details,t.T("按 API 令牌单价估算，不含工具费用","API token estimate, excluding tool fees"));
            var tiers=new ToolStripMenuItem(t.T("缺失档位时使用","Unreported tier")+"  ·  "+CostDisplay.Tier(prefs.FallbackTier));
            costs.DropDownItems.Add(tiers);
            TierItem(tiers,"",t.T("跟随 Codex 配置","Follow Codex config")+"  ·  "+CostDisplay.Tier(prefs.ConfiguredTier));
            TierItem(tiers,"standard","Standard");
            TierItem(tiers,"fast","Fast");
            TierItem(tiers,"ultrafast","Ultrafast");
            costs.DropDownItems.Add(new ToolStripSeparator());
            Info(costs,"OpenAI   "+sync.Prices.Date+(sync.PriceOffline?t.T("（离线）","  (offline)"):""));
            if(code!="USD"){
                Info(costs,"Frankfurter   "+fx.Date+(sync.FxOffline?t.T("（离线）","  (offline)"):""));
                Info(costs,fx.Conversion());
            }
            Pick(costs,t.T("自动更新价格和汇率","Auto-update prices and FX"),prefs.Online,delegate{prefs.Online=!prefs.Online;change();});
            var update=new ToolStripMenuItem(sync.Busy?t.T("正在更新…","Updating…"):t.T("立即更新价格和汇率","Refresh prices and FX now"));
            update.Enabled=!sync.Busy;update.Click+=delegate{refresh();};costs.DropDownItems.Add(update);
        }
    }
}
