using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        // Separate opt-in smoke test. Report field coverage only, never account data or response bodies.
        internal static int VerifyQuotaSources(){
            try{
                using(var hub=new QuotaHub(true,QuotaHub.Read)){
                    hub.RequestAll(false);
                    bool ok=WaitForQuotas(hub,24000);
                    var lines=new StringBuilder();
                    for(int i=0;i<3;i++){
                        var s=hub.Get(i).Data;
                        bool ready=s!=null&&s.HasValues;
                        ok&=ready;
                        lines.Append((ready?"OK  ":"UNAVAILABLE  ")+QuotaText.Services[i]);
                        if(ready&&i==1)lines.AppendFormat("  balance={0} today={1} currency={2} recordedDays={3}",
                            s.Balance.HasValue,s.Today.HasValue&&QuotaText.TodayValid(s,DateTime.UtcNow),
                            !String.IsNullOrEmpty(s.Currency),s.Days.Count);
                        else if(ready)lines.AppendFormat("  groups={0} windows={1} remaining={2} reset={3}",
                            s.Windows.Select(w=>w.Group).Distinct().Count(),s.Windows.Count,
                            s.Windows.Count(w=>w.Remaining.HasValue),s.Windows.Count(w=>w.ResetUtc.HasValue));
                        lines.AppendLine();
                    }
                    File.WriteAllText("quota-check.txt",lines.ToString(),Encoding.UTF8);
                    return ok?0:2;
                }
            }catch(Exception){return 1;}
        }
        static bool WaitForQuotas(QuotaHub hub,int ms){
            return SpinWait.SpinUntil(()=>!hub.Get(0).Busy&&!hub.Get(1).Busy&&!hub.Get(2).Busy,ms);
        }
        static QuotaSnapshot QuotaExample(int id){
            var utc=DateTime.UtcNow;
            var s=new QuotaSnapshot{UpdatedUtc=utc,Source=new[]{"Codex CLI","dsh 桌面端","Antigravity Observer"}[id]};
            if(id==0){
                s.Windows.Add(new QuotaWindow{Group="Codex",Label="每周",Remaining=68,ResetUtc=utc.AddHours(79.5)});
            }else if(id==1){
                s.Balance=26.85m;s.Today=1.52m;s.Currency="CNY";s.FirstReadingUtc=DateTime.Today.ToUniversalTime();
                decimal[] prices={.75m,1.25m,0,2.05m,.95m,.48m,1.52m};
                for(int i=0;i<7;i++)if(i!=2)s.Days[DateTime.Today.AddDays(i-6)]=prices[i];
            }else{
                s.Windows.Add(new QuotaWindow{Group="Gemini",Label="5 小时",Remaining=72.5,ResetUtc=utc.AddMinutes(114)});
                s.Windows.Add(new QuotaWindow{Group="Gemini",Label="本周",Remaining=48,ResetUtc=utc.AddHours(104.5)});
                s.Windows.Add(new QuotaWindow{Group="Claude",Label="5 小时",Remaining=16,ResetUtc=utc.AddMinutes(34)});
                s.Windows.Add(new QuotaWindow{Group="Claude",Label="本周",Remaining=83});
            }
            return s;
        }
        void CheckHoverPoint(Pet pet,Point pt){
            if(Runner)HoverAt(pet.Hit(pet.PointToClient(pt))?pet:null,pt);
            else TrackPointer(pt);
        }
        void CheckOfflineSpend(){
            // Synthetic dsh exports. The reader never sees the intermediate debit or recharge.
            DateTime day=new DateTime(2025,5,9);
            var epoch=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
            long first=(long)(day.AddHours(9).AddMinutes(7).ToUniversalTime()-epoch).TotalMilliseconds;
            string path=Path.Combine(testDir,"wallet-desktop.json"),cli=Path.Combine(testDir,"wallet-cli.json");
            Action<string,long,int> write=(name,stamp,units)=>{
                string data=@"{""accounting"":{""version"":1,""active"":""sample"",""books"":{""sample"":
                    {""currency"":""CNY"",""lastAt"":@last,""days"":{""2025-05-09"":
                    {""firstAt"":@first,""lastUnits"":1537000000,""debitUnits"":@units,""creditUnits"":500000000}}}}}}";
                File.WriteAllText(name,data.Replace("@first",first.ToString()).Replace("@last",stamp.ToString())
                    .Replace("@units",units.ToString()));
            };
            Func<int,QuotaSnapshot> read=id=>FileQuotas.Resolve(path,cli,day);
            try{
                write(path,first,15000000);
                using(var before=new QuotaHub(true,read)){
                    before.Request(1,false);
                    Require(WaitForQuotas(before,2000)&&before.Get(1).Data.Today==.15m,"dsh first read uses the daily cumulative debit");
                }
                write(path,first+600000,63000000);
                write(cli,first+120000,52000000);
                using(var after=new QuotaHub(true,read)){
                    after.Request(1,false);
                    Require(WaitForQuotas(after,2000)&&after.Get(1).Data.Today==.63m&&after.Get(1).Data.Days[day]==.63m,
                        "dsh restart picks up spending while closed, without pooling CLI or adding credits");
                    var data=after.Get(1).Data;
                    Require(QuotaText.FirstReading(data,data.UpdatedUtc)=="今日首条记录 09:07"&&
                        QuotaText.FirstReading(data,data.UpdatedUtc.AddDays(1))=="","dsh first observation is local and date-bound");
                    after.Request(1,true);
                    Require(WaitForQuotas(after,2000)&&after.Get(1).Data.Today==.63m,
                        "dsh explicit refresh of a cumulative ledger is idempotent");
                }
                var next=FileQuotas.Resolve(path,cli,day.AddDays(1));
                Require(next.Today==null&&next.Days[day]==.63m,"dsh midnight keeps yesterday in history only");
                write(cli,first+900000,0);
                Require(read(1).Today==0m&&read(1).Source=="dsh 本地端","newer CLI true zero never inherits another wallet's debit");
            }finally{File.Delete(path);File.Delete(cli);}
        }
        void CheckQuotas(){
            Fresh();Draw();
            CodexQuota.SelfTest();FileQuotas.SelfTest();CheckOfflineSpend();
            var init=new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(CodexQuota.Init);
            Func<object,string,object> field=(obj,key)=>((System.Collections.Generic.Dictionary<string,object>)obj)[key];
            Require((string)field(field(field(init,"params"),"clientInfo"),"version")==typeof(Program).Assembly.GetName().Version.ToString(3),
                "Codex client version matches the running assembly");
            Require(quotas.Enabled&&state.HoverQuota&&pets.All(Blank),"quota adapters, offline fixtures and preferences");
            var utc=DateTime.UtcNow;
            var w=new QuotaWindow{Remaining=0,ResetUtc=utc.AddSeconds(1)};
            Require(QuotaText.Percent(w,utc)=="0%"&&QuotaText.Percent(w,utc.AddSeconds(1))=="待同步","true zero distinct from expired window");
            w.ResetUtc=null;w.Remaining=null;
            Require(QuotaText.Left(w,utc)=="未提供重置时间"&&QuotaText.Percent(w,utc)=="—","missing fields remain unknown");
            var old=QuotaExample(1);old.UpdatedUtc=utc.AddDays(-1);
            Require(QuotaText.Stale(old,utc)&&!QuotaText.TodayValid(old,utc)&&QuotaText.Money(null,"CNY")=="—","stale wallet never attributes yesterday to today");
            var left=new Rectangle(-1920,-150,1920,1040);
            var pos=QuotaTip.Position(left,new Point(-1910,-128),new Point(-1910,50),new Size(432,374),8);
            Require(left.Contains(pos)&&pos.Y>50,"top corner card falls below pet on negative monitor");
            using(var gate=new ManualResetEvent(false))
            using(var done=new ManualResetEvent(false))
            using(var hub=new QuotaHub(true,id=>{
                if(id==0){gate.WaitOne(3200);done.Set();}
                if(id==2)throw new InvalidDataException();
                return QuotaExample(id);
            })){
                hub.RequestAll(false);
                Require(SpinWait.SpinUntil(()=>!hub.Get(1).Busy&&!hub.Get(2).Busy,2500)&&hub.Get(0).Busy&&
                    hub.Get(1).Data.HasValues&&!hub.Get(2).Data.HasValues,"slow and failed sources do not block other cards");
                hub.Enable(false);hub.RequestAll(true);gate.Set();
                Require(done.WaitOne(1800)&&hub.Get(0).Data==null&&hub.Get(1).Data==null&&!hub.Get(0).Busy,"disable clears pending views and ignores late replies");
            }
            int reads=0;
            using(var gate=new ManualResetEvent(false))
            using(var hub=new QuotaHub(true,id=>{
                var n=Interlocked.Increment(ref reads);
                if(n==1)gate.WaitOne(3000);
                var s=QuotaExample(id);s.Balance=n;return s;
            })){
                hub.Request(0,false);
                Require(SpinWait.SpinUntil(()=>Volatile.Read(ref reads)==1,1600),"query started");
                hub.Enable(false);hub.Enable(true);hub.Request(0,false);
                Require(hub.Get(0).Busy&&hub.Get(0).Data==null,"new request visible during quick re-enable");
                gate.Set();
                Require(WaitForQuotas(hub,2000)&&reads==2&&hub.Get(0).Data.Balance==2,"quick re-enable ignores old result and runs once");
                hub.Request(0,false);
                Require(!hub.Get(0).Busy&&reads==2,"ordinary redraw reuses recent data");
                hub.Request(0,true);
                Require(WaitForQuotas(hub,1700)&&reads==3,"explicit refresh bypasses cache immediately");
            }
            var d=pets[0];var pt=new Point(d.Feet.X,d.Feet.Y-d.BodyHeight/2);
            CheckHoverPoint(d,pt);now+=.45;CheckHoverPoint(d,pt);
            Require(!tip.Visible&&quotas.Get(0).Data==null,"passing pointer makes no request");
            now+=.4;CheckHoverPoint(d,pt);
            Require(WaitForQuotas(quotas,2000)&&tip.Visible&&tip.Ghost&&tip.Handle!=GetForegroundWindow()&&
                 quotas.Get(0).Data.HasValues&&quotas.Get(1).Data==null&&quotas.Get(2).Data==null,"stable hover reads only its own source without activation");
            CheckHoverPoint(d,new Point(d.Left+2,d.Top+2));Require(!tip.Visible,"leaving opaque pixels dismisses hover");
            HoverAt(d,pt);now+=1;HoverAt(d,pt);
            OnDown(d,new MouseEventArgs(MouseButtons.Left,1,0,0,0));
            Require(!tip.Visible&&!AllowHover,"pointer press closes hover before drag");Release(false);
            HoverAt(d,pt);now+=1;HoverAt(d,pt);SetAway(true);
            Require(!tip.Visible&&!AllowHover,"fullscreen dismisses hover");SetAway(false);
            SetHover(false);Require(!AllowHover&&!store.Load().HoverQuota&&quotas.Enabled,"hover preference independent from ledger");SetHover(true);
            ChangeMode(Mode.Focus);Require(!AllowHover,"focus prevents hover");ChangeMode(Mode.Quiet);
            GhostMode(true);Require(!AllowHover,"mouse passthrough prevents hover");GhostMode(false);
            BuildMenu();Require(menu.Items.OfType<ToolStripMenuItem>().Any(b=>b.Text=="工作手账"),"menu ledger entry");
            current=1;Notebook();journal.Controls.OfType<Button>().First(b=>b.Text=="工作手账").PerformClick();
            Require(book.Visible&&!journal.Visible&&!AllowHover&&WaitForQuotas(quotas,3000)&&SpinWait.SpinUntil(()=>!jobs.Busy,2000)&&
                Enumerable.Range(0,3).All(i=>quotas.Get(i).Data.HasValues),"living journal switches to shared work ledger");
            book.Pulse(true);
            var prev=quotas.Get(0);
            book.Controls.OfType<Button>().First(b=>b.Text=="刷新全部").PerformClick();
            Require(WaitForQuotas(quotas,3000)&&prev!=quotas.Get(0),"refresh button refetches Codex immediately");
            book.Pulse(true);book.Refresh();
            using(var img=Art.New(book.Width,book.Height)){
                book.DrawToBitmap(img,new Rectangle(Point.Empty,book.Size));img.Save("work.png",ImageFormat.Png);
            }
            var origin=book.Location;
            foreach(float z in new[]{1f,1.25f,1.5f,2f,DisplayDpi.ForWindow(book.Handle)}){
                book.Reflow(Screen.FromHandle(book.Handle).WorkingArea,z,origin);
                Require(book.Controls.Cast<Control>().Where(b=>b.Visible).All(x=>book.ClientRectangle.Contains(x.Bounds)),"work controls fit "+z+"x");
            }
            SetAway(true);Require(!book.Visible,"fullscreen hides work ledger");SetAway(false);
            Require(book.Visible&&!journal.Visible,"only the visible book comes back");
            book.Controls.OfType<Button>().First(b=>b.Text=="额度联动 · 开").PerformClick();
            Require(!quotas.Enabled&&!store.Load().LinkQuota&&Enumerable.Range(0,3).All(i=>quotas.Get(i).Data==null),"link switch clears data and persists");
            book.Controls.OfType<Button>().First(b=>b.Text=="额度联动 · 关").PerformClick();
            Require(quotas.Enabled&&WaitForQuotas(quotas,2500)&&quotas.Get(2).Data.Windows.Count==4,"enabling reloads all sources");
            book.Controls.OfType<Button>().First(b=>b.Text=="生活手账").PerformClick();
            Require(!book.Visible&&journal.Visible,"return to living journal");journal.Close();book.Close();
            CaptureHovers();
            Require(pets.All(Blank)&&!File.ReadAllText(Path.Combine(testDir,"home.json")).Contains("26.85"),"no training or quota values saved");
        }
        void CaptureHovers(){
            int step=(int)Math.Ceiling(310*pets.Max(p=>p.ScaleFactor));
            int y=(int)(step*.16);
            using(var img=Art.New(3*step,(int)(step*1.81)))
            using(var g=Art.PenBoard(img)){
                g.Clear(LedgerPaint.Paper);
                LedgerPaint.Mid(g,"工作速览    ·    示例数据",step*.045f,LedgerPaint.Muted,0,0,img.Width,y,true);
                for(int i=0;i<3;i++){
                    var p=pets[i];var view=quotas.Get(i);
                    tip.ShowFor(p,i,view,DateTime.UtcNow,jobs.Get(i),true);
                    Require(tip.Visible&&p.Area.Contains(tip.Bounds),"hover stays inside work area "+i);
                    int center=step*i+step/2,bottom=y+(int)(step*1.13);
                    tip.DrawPreview(g,center-tip.DrawSize.Width/2,bottom-tip.DrawSize.Height);
                    art.Draw(g,i,WorkArt.Pose(i,jobs.Get(i).State,0),center,img.Height-step*.04f,step*.46f);
                    tip.Clear();
                }
                img.Save("hover.png",ImageFormat.Png);
            }
        }
    }
}
