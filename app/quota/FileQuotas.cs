using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string,object>;

namespace Nest {
    // Read only the producer's quota exports. Never follow any file names from the JSON.
    internal static class FileQuotas {
        const int MaxBytes=2*1024*1024;
        const decimal UnitsPerCurrency=100000000m; // dsh accounting v1
        static readonly DateTime Epoch=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
        static readonly CultureInfo Inv=CultureInfo.InvariantCulture;

        static object Field(Map map,string key){
            object value;
            return map!=null&&key!=null&&map.TryGetValue(key,out value)?value:null;
        }
        static Map Obj(Map map,string key){return Field(map,key) as Map;}
        static string Str(Map map,string key){return (Field(map,key) as string??"").Trim();}
        static decimal? Number(object value){
            if(value is decimal)return (decimal)value;
            if(value is int)return (int)value;
            if(value is long)return (long)value;
            if(value is double||value is string){
                decimal d;
                if(decimal.TryParse(Convert.ToString(value,Inv),NumberStyles.Float,Inv,out d))return d;
            }
            return null;
        }
        static decimal? Money(object value,bool allowNegative){
            var n=Number(value);
            if(!n.HasValue||(!allowNegative&&n<0)||Math.Abs(n.Value)>1000000000000m)return null;
            return n;
        }
        static DateTime? Stamp(object raw){
            decimal? n=Number(raw);
            if(!n.HasValue||n<1000000000000m||n>32503680000000m)return null;
            return Epoch.AddMilliseconds((double)n.Value);
        }
        static DateTime Day(string text){
            DateTime value;
            return DateTime.TryParseExact(text,"yyyy-MM-dd",Inv,DateTimeStyles.None,out value)?value:DateTime.MinValue;
        }
        static Map Json(string contents){
            return new JavaScriptSerializer{MaxJsonLength=MaxBytes,RecursionLimit=32}.DeserializeObject(contents) as Map;
        }
        static Map Load(string path,out DateTime written){
            var info=new FileInfo(path);
            written=info.LastWriteTimeUtc;
            // A writer may be replacing the snapshot while the desktop is running.
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                long n=stream.Length;
                if(n<2||n>MaxBytes)return null;
                byte[] data=new byte[(int)n];
                int filled=0;
                while(filled<data.Length){
                    int read=stream.Read(data,filled,data.Length-filled);
                    if(read<=0)return null;
                    filled+=read;
                }
                if(stream.Length!=n||File.GetLastWriteTimeUtc(path)!=written)return null;
                return Json(new UTF8Encoding(false,true).GetString(data).TrimStart('\uFEFF'));
            }
        }
        static string Caption(string label,string fallback){
            if(label.Length<1||label.Length>36||label.Any(c=>!Char.IsLetterOrDigit(c)&&" .-+_/()".IndexOf(c)<0))
                return fallback;
            return label;
        }
        static string GroupName(Map group){
            string key=Str(group,"key").ToLowerInvariant();
            if(key=="claude")return "Claude";
            if(key=="argon")return "Argon";
            string label=Str(group,"label");
            // Observer can assign the generic key "gemini" to a new group.
            if(key=="gemini"&&(label==""||label=="Quota"||label.IndexOf("Gemini",StringComparison.OrdinalIgnoreCase)>=0))
                return "Gemini";
            return Caption(label,Caption(key,"其他模型"));
        }
        static QuotaSnapshot Observer(Map root){
            var accounts=Obj(root,"accounts");
            if(accounts==null||Number(Field(root,"version"))!=1m)return null;
            DateTime newest=DateTime.MinValue;
            Map selected=null;
            foreach(var entry in accounts.Values.OfType<Map>()){
                var t=Stamp(Field(entry,"updatedAtMs"));
                if(t.HasValue&&t.Value>newest){selected=entry;newest=t.Value;}
            }
            if(selected==null||newest>DateTime.UtcNow.AddMinutes(5))return null;
            var groups=Field(selected,"groups") as object[];
            if(groups==null)return null;
            var snapshot=new QuotaSnapshot{UpdatedUtc=newest,Source="Antigravity Observer",
                Notice=accounts.Count>1?"多账号，仅显示最近更新的快照":"最近一次账号快照"};
            foreach(var g in groups.OfType<Map>().Take(20)){
                var buckets=Field(g,"buckets") as object[];
                if(buckets==null)continue;
                string group=GroupName(g);
                foreach(var b in buckets.OfType<Map>().Take(8)){
                    string kind=Str(b,"windowKind");
                    var label=kind=="5h"?"5 小时":kind=="weekly"?"本周":
                              Caption(Str(b,"windowLabel"),Caption(kind,"其他周期"));
                    decimal? remaining=Number(Field(b,"remainingPct"));
                    if(!remaining.HasValue)remaining=100m-Number(Field(b,"usedPct"));
                    if(remaining<0||remaining>100)remaining=null;
                    snapshot.Windows.Add(new QuotaWindow{
                        Group=group,Label=label,Remaining=(double?)remaining,
                        ResetUtc=Stamp(Field(b,"resetMs"))??Stamp(Field(b,"resetAtMs"))
                    });
                }
            }
            return snapshot.HasValues?snapshot:null;
        }
        internal static QuotaSnapshot Antigravity(){
            string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".gemini","config","plugins","gemini-neko-cockpit","account_quotas.json");
            if(!File.Exists(path))return QuotaSnapshot.Missing("请先在 Observer 中同步额度");
            try{
                DateTime written;
                var snapshot=Observer(Load(path,out written));
                if(snapshot!=null)return snapshot;
            }catch(Exception){ /* Do not expose account names or JSON contents in errors. */ }
            return QuotaSnapshot.Missing("Observer 快照暂不可用");
        }
        static string Currency(string currency){
            return currency.Length==3&&currency.All(c=>(c>='a'&&c<='z')||(c>='A'&&c<='Z'))
                ?currency.ToUpperInvariant():"";
        }
        static decimal? Units(Map row,string key,bool signed){
            var n=Number(Field(row,key));
            if(!n.HasValue||n!=decimal.Truncate(n.Value))return null;
            return Money(n.Value/UnitsPerCurrency,signed);
        }
        static QuotaSnapshot Ledger(Map root,DateTime written,DateTime today,string source){
            var accounting=Obj(root,"accounting");
            var books=Obj(accounting,"books");
            if(books!=null&&Number(Field(accounting,"version"))!=1m)return null;
            var book=Obj(books,Str(accounting,"active"));
            if(books!=null&&books.Count>0&&book==null)return null;
            var days=Obj(book,"days");
            string currency=Currency(Str(book,"currency"));
            string summaryCurrency=Currency(Str(root,"lastCurrency"));
            if(currency=="")currency=summaryCurrency;
            if(currency=="")return null;
            bool summaryMatches=currency==summaryCurrency;
            bool single=books==null||books.Count<=1;
            var bookTime=Stamp(Field(book,"lastAt"));
            var stamp=bookTime??written;
            if(stamp<Epoch||stamp>DateTime.UtcNow.AddMinutes(5))return null;
            var date=Day(Str(root,"date"));
            DateTime last=bookTime.HasValue?stamp.ToLocalTime().Date:date;
            if(last==DateTime.MinValue||last>today)return null;
            // A copied legacy file can have a fresh modification time but an old data date.
            // Do not let it outrank a newer observation from the other local producer.
            if(!bookTime.HasValue&&stamp.ToLocalTime().Date>last)stamp=last.AddDays(1).ToUniversalTime().AddTicks(-1);
            var snapshot=new QuotaSnapshot{UpdatedUtc=stamp,Currency=currency,Source=source};
            var latest=Obj(days,last.ToString("yyyy-MM-dd",Inv));
            // The first snapshot is the start of the local record, not a payment.
            var first=Stamp(Field(latest,"firstAt"));
            if(first.HasValue&&last==today&&first.Value<=stamp&&first.Value.ToLocalTime().Date==today)
                snapshot.FirstReadingUtc=first;
            snapshot.Balance=Units(latest,"lastUnits",true);
            if(!snapshot.Balance.HasValue&&single&&summaryMatches&&last==date)
                snapshot.Balance=Money(Field(root,"lastBalance"),true);
            bool usedLegacy=false;
            var history=Obj(root,"history");
            for(int i=0;i<7;i++){
                DateTime day=today.AddDays(-i);
                if(day>last)continue;
                string key=day.ToString("yyyy-MM-dd",Inv);
                var row=Obj(days,key);
                decimal? debit=Units(row,"debitUnits",false);
                if(!debit.HasValue&&single&&summaryMatches&&day==date)
                    debit=Money(Field(root,"todayUsage"),false);
                // Never pool different accounts, currencies or the desktop and CLI files.
                if(!debit.HasValue&&single&&summaryMatches&&row==null){
                    debit=Money(Field(history,key),false);
                    if(debit.HasValue&&book!=null)usedLegacy=true;
                }
                if(!debit.HasValue)continue;
                snapshot.Days[day]=debit.Value;
                if(i==0)snapshot.Today=debit;
            }
            if(last<today)snapshot.Notice="尚无今日快照";
            else if(!single)snapshot.Notice="仅显示当前账本";
            else if(usedLegacy)snapshot.Notice="含旧版消费记录";
            if(!snapshot.Balance.HasValue&&!snapshot.Today.HasValue)return null;
            return snapshot;
        }
        internal static QuotaSnapshot Resolve(string desktop,string cli,DateTime today){
            QuotaSnapshot best=null;
            bool found=false;
            foreach(string path in new[]{desktop,cli}){
                if(!File.Exists(path))continue;
                found=true;
                try{
                    DateTime written;
                    var data=Load(path,out written);
                    var candidate=Ledger(data,written,today,path==desktop?"dsh 桌面端":"dsh 本地端");
                    if(candidate!=null&&(best==null||best.UpdatedUtc<candidate.UpdatedUtc))best=candidate;
                }catch(Exception){ /* The other producer may still have a valid snapshot. */ }
            }
            return best??QuotaSnapshot.Missing(found?"dsh 用量快照暂不可用":"请先在 dsh 中刷新用量");
        }
        internal static QuotaSnapshot Dsh(){
            return Resolve(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                          "dsh-desktop","harness",".dshw-usage.json"),
                          Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                          ".dsh",".dshw-usage.json"),DateTime.Today);
        }

        static void Check(bool ok,string expected){
            if(!ok)throw new InvalidOperationException("Quota snapshot: "+expected);
        }
        internal static void SelfTest(){
            var now=new DateTime(2025,5,9);
            var stamp=now.AddHours(11).ToUniversalTime();
            var cli=Json(@"{""date"":""2025-05-09"",""lastBalance"":15.08,""lastCurrency"":""CNY"",""todayUsage"":0,
                ""history"":{""2025-05-01"":1,""2025-05-03"":2.2,""2025-05-07"":1.21}}");
            var sample=Ledger(cli,stamp,now,"");
            Check(sample!=null&&sample.Balance==15.08m&&sample.Today==0m&&sample.Days.Count==3&&
                  sample.Days[now.AddDays(-2)]==1.21m,"seven local days including true zero");
            sample=Ledger(cli,stamp,now.AddDays(1),"");
            Check(sample.Today==null&&sample.Days.Count==2&&sample.Notice!="","old amount never presented as today");
            sample=Ledger(cli,stamp.AddDays(1),now.AddDays(1),"");
            Check(sample.UpdatedUtc.ToLocalTime().Date==now&&sample.Today==null,"copied file remains stale");
            cli["accounting"]=Json(@"{""active"":""two"",""version"":1,""books"":{
                ""one"":{""currency"":""USD""},
                ""two"":{""currency"":""CNY"",""days"":{
                  ""2025-05-09"":{""lastUnits"":122500000,""debitUnits"":33000000,""creditUnits"":1000000000},
                  ""2025-05-06"":{""debitUnits"":42000000}}}}}");
            sample=Ledger(cli,stamp,now,"");
            Check(sample!=null&&sample.Balance==1.225m&&sample.Today==.33m&&sample.Days.Count==2&&
                sample.Days[now.AddDays(-3)]==.42m,"active ledger only, credit excluded");
            Obj(cli,"accounting")["active"]="missing";
            Check(Ledger(cli,stamp,now,"")==null,"do not guess ledger");
            var ag=Json(@"{""version"":1,""accounts"":{
                ""old"":{""updatedAtMs"":1720000000000,""groups"":[{""key"":""argon"",""buckets"":[{""remainingPct"":78}]}]},
                ""new"":{""updatedAtMs"":1730000000000,""groups"":[
                   {""key"":""gemini"",""buckets"":[{""windowKind"":""5h"",""remainingPct"":0,""resetMs"":1730000010000},
                     {""windowKind"":""weekly"",""remainingPct"":null}]},
                   {""key"":""claude"",""buckets"":[{""windowKind"":""weekly"",""usedPct"":7.5}]},
                   {""key"":""extra"",""label"":""Other"",""buckets"":[{""windowLabel"":""Daily"",""remainingPct"":105}]}]}}}");
            var g=Observer(ag);
            Check(g!=null&&g.Windows.Count==4&&g.Windows[0].Remaining==0&&g.Windows[1].Remaining==null&&
                  g.Windows[0].Label=="5 小时"&&g.Windows[0].ResetUtc==g.UpdatedUtc.AddSeconds(10)&&
                  g.Windows[2].Group=="Claude"&&g.Windows[2].Remaining==92.5&&g.Windows[3].Remaining==null,
                  "one Observer account, absolute reset and missing data");
            Check(Observer(Json(@"{""version"":1,""accounts"":{}}"))==null,"empty account list");
        }
    }
}
