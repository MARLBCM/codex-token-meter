using System;
using System.Globalization;

namespace CodexTokenMeter {
    internal static class CostDisplay {
        internal static string Amount(Usage u,FxRate unit,bool turn=false,bool compact=false){
            if(unit==null||!u.Bill.HasCost || (turn&&(!u.HasTurn||u.Bill.TurnCovered==0)))return "—";
            bool partial=turn?u.Bill.TurnCovered!=u.TurnTotal:u.Bill.Partial(u.Total);
            return "≈"+unit.Format(turn?u.Bill.TurnUsd:u.Bill.TotalUsd,compact)+(partial?"*":"");
        }
        internal static string TurnAndLast(Usage u,FxRate unit){
            string turn=!u.HasTurn||u.Bill.TurnCovered==0?"—":unit.Format(u.Bill.TurnUsd)+(u.Bill.TurnCovered==u.TurnTotal?"":"*");
            return turn+" / "+(u.Bill.LastPriced?unit.Format(u.Bill.LastUsd):"—");
        }
        internal static string Tier(string tier){
            if(String.IsNullOrEmpty(tier)||tier=="unknown")return "—";
            return Char.ToUpperInvariant(tier[0])+tier.Substring(1);
        }
        internal static string TierLabel(UiText t,Bill bill){
            string tier=bill.MultipleTiers?t.T("多档位","Mixed tiers"):Tier(bill.Tier);
            return tier+(bill.AssumedTier?t.T("（推定）"," (assumed)"):"");
        }
        internal static string ModelLabel(UiText t,Bill bill){
            return bill.MultipleModels?t.T("多模型","Multiple models"):
                String.IsNullOrEmpty(bill.Model)?t.T("模型未知","Unknown model"):bill.Model;
        }
        internal static string Footer(UiText text,Usage usage,bool fees){
            if(!usage.Local)return text.OpenChat;
            if(fees&&usage.Total>0){
                if(!usage.Bill.HasCost)return text.T("暂无可用报价","No price available");
                if(usage.Bill.Partial(usage.Total))return text.T("* 仅计入有报价的请求","* Partial estimate");
                if(usage.Bill.AssumedRetention)return text.T("缓存写入时长按 30 分钟估算","Assumed 30 min cache writes");
            }
            return text.Weighted;
        }
        internal static string Count(Bill bill){
            return bill.Priced.ToString("N0",CultureInfo.InvariantCulture)+" / "+(bill.Priced+bill.Skipped).ToString("N0",CultureInfo.InvariantCulture);
        }
    }
}
