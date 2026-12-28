using System;
using System.Diagnostics;
using System.Threading;
using System.Linq;
using System.Globalization;
using System.IO;
using System.Collections.Generic;

namespace Nest {
    internal static class QuotaText {
        internal static readonly string[] Services={"Codex","dsh","Antigravity"};
        internal static readonly string[] Sources={"Codex 客户端","dsh 账本","Observer 快照"};
        static readonly CultureInfo Digits=CultureInfo.InvariantCulture;
        internal static bool Stale(QuotaSnapshot s,DateTime utc){
            return s==null||s.UpdatedUtc==default(DateTime)||s.UpdatedUtc>utc.AddMinutes(3)||utc-s.UpdatedUtc>TimeSpan.FromMinutes(15);
        }
        internal static bool TodayValid(QuotaSnapshot s,DateTime utc){
            return s!=null&&s.UpdatedUtc!=default(DateTime)&&s.UpdatedUtc.ToLocalTime().Date==utc.ToLocalTime().Date;
        }
        internal static string FirstReading(QuotaSnapshot s,DateTime utc){
            if(!TodayValid(s,utc)||!s.FirstReadingUtc.HasValue)return "";
            return "今日首条记录 "+s.FirstReadingUtc.Value.ToLocalTime().ToString("HH:mm",Digits);
        }
        internal static string Stamp(QuotaSnapshot s,DateTime utc){
            if(s==null||s.UpdatedUtc==default(DateTime))return "暂无时间";
            return s.UpdatedUtc.ToLocalTime().ToString(TodayValid(s,utc)?"HH:mm:ss":"MM/dd HH:mm",Digits);
        }
        internal static string Money(decimal? amount,string currency){
            if(!amount.HasValue)return "—";
            string unit=currency=="CNY"?"¥":currency=="USD"?"$":(currency??"")+" ";
            decimal n=amount.Value;
            if(n>0&&n<.0001m)return "<"+unit+"0.0001";
            return unit+n.ToString(n!=0&&Math.Abs((double)n)<1?"0.00##":"0.00",Digits);
        }
        internal static string Percent(QuotaWindow w,DateTime utc){
            if(w.Expired(utc))return "待同步";
            if(!w.Remaining.HasValue||Double.IsNaN(w.Remaining.Value)||w.Remaining<0||w.Remaining>100)return "—";
            if(w.Remaining>0&&w.Remaining<.1)return "<0.1%";
            return w.Remaining.Value.ToString("0.#",Digits)+"%";
        }
        internal static string Left(QuotaWindow w,DateTime now){
            if(!w.ResetUtc.HasValue)return "未提供重置时间";
            TimeSpan t=w.ResetUtc.Value-now;
            if(t.TotalSeconds<=0)return "已到重置时间";
            if(t.TotalDays>=1)return t.Days+" 天 "+t.Hours+" 小时后重置";
            if(t.TotalHours>=1)return t.Hours+" 小时 "+t.Minutes+" 分后重置";
            if(t.TotalMinutes>=1)return (int)Math.Ceiling(t.TotalMinutes)+" 分钟后重置";
            return Math.Max(1,(int)Math.Ceiling(t.TotalSeconds))+" 秒后重置";
        }
        internal static string Title(QuotaWindow w,int id){
            return string.IsNullOrEmpty(w.Group)||String.Equals(w.Group,Services[id],StringComparison.OrdinalIgnoreCase)
                ?w.Label:w.Group+"  "+w.Label;
        }
        internal static string Status(QuotaSnapshot s,bool busy,DateTime utc){
            if(busy)return "读取中";
            if(s==null||!s.HasValues||!String.IsNullOrEmpty(s.Error))return "待同步";
            if(Stale(s,utc))return "旧快照";
            if(s.Windows.Any(w=>w.Expired(utc)||!w.Remaining.HasValue))return "待同步";
            return "已读取";
        }
    }

    // Independent, single-flight workers. No GUI call, network or file read on a paint path.
    internal sealed class QuotaHub:IDisposable {
        internal sealed class View {
            internal readonly QuotaSnapshot Data;
            internal readonly bool Busy;
            internal View(QuotaSnapshot s,bool busy){Data=s;Busy=busy;}
        }
        sealed class Slot {
            internal View Current=new View(null,false);
            internal double Next;
            internal bool Running;
            internal int Generation;
            internal DateTime? Expected;
        }
        readonly Slot[] slots={new Slot(),new Slot(),new Slot()};
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly Func<int,QuotaSnapshot> reader;
        readonly object gate=new object();
        bool enabled,disposed;
        internal QuotaHub(bool active,Func<int,QuotaSnapshot> provider){
            enabled=active;reader=provider;
        }
        internal static QuotaSnapshot Read(int id){
            switch(id){
                case 0:return CodexQuota.Read();
                case 1:return FileQuotas.Dsh();
                case 2:return FileQuotas.Antigravity();
                default:throw new ArgumentOutOfRangeException("id");
            }
        }
        internal bool Enabled {get{lock(gate)return enabled;}}
        internal View Get(int id){lock(gate)return slots[id].Current;}
        internal void Enable(bool on){
            lock(gate){
                if(disposed||enabled==on)return;
                enabled=on;
                foreach(var slot in slots){
                    Reset(slot);
                }
            }
        }
        static void Reset(Slot slot){
            slot.Generation++;
            slot.Current=new View(null,false);slot.Expected=null;slot.Next=0;
        }
        internal void Forget(int id){lock(gate)Reset(slots[id]);}
        internal void RequestAll(bool force){
            for(int i=0;i<3;i++)Request(i,force);
        }
        internal void Request(int id,bool force){
            Slot slot=slots[id];
            lock(gate){
                if(!enabled||disposed||slot.Current.Busy)return;
                bool due=slot.Expected.HasValue&&slot.Expected.Value<=DateTime.UtcNow;
                if(!force&&!due&&clock.Elapsed.TotalSeconds<slot.Next)return;
                slot.Current=new View(slot.Current.Data,true);
                // A previous generation may still be finishing. It will consume the new request.
                if(slot.Running)return;
                slot.Running=true;
            }
            ThreadPool.QueueUserWorkItem(delegate{ReadSlot(slot,id);});
        }
        void ReadSlot(Slot slot,int id){
            for(;;){
                int ticket;
                lock(gate){
                    if(disposed||!enabled||!slot.Current.Busy){slot.Running=false;return;}
                    ticket=slot.Generation;
                }
                QuotaSnapshot value=null;
                try{value=reader(id);}catch(Exception){ }
                if(value==null)value=QuotaSnapshot.Missing("读取失败，请稍后重试");
                lock(gate){
                    if(disposed||!enabled||!slot.Current.Busy){slot.Running=false;return;}
                    if(slot.Generation!=ticket)continue;
                    slot.Running=false;
                    slot.Current=new View(value,false);
                    DateTime utc=DateTime.UtcNow;
                    slot.Expected=value.Windows.Where(w=>w.ResetUtc.HasValue&&w.ResetUtc.Value>utc).Select(w=>w.ResetUtc).Min();
                    slot.Next=clock.Elapsed.TotalSeconds+(id==0?(value.HasValues?120:35):15);
                    return;
                }
            }
        }
        public void Dispose(){
            lock(gate){disposed=true;enabled=false;foreach(var s in slots)s.Current=new View(null,false);}
        }
    }
}
