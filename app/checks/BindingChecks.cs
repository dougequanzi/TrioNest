using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        void CheckBindings(){
            var json=new JavaScriptSerializer();
            Require(json.Deserialize<Profile>("{}").Sources.SequenceEqual(new[]{0,1,2}),"legacy profile has the original three sources");
            Require(json.Deserialize<Profile>(@"{""Sources"":[1,1,88]}").Sources.SequenceEqual(new[]{1,-1,-1})&&
                json.Deserialize<Profile>(@"{""Sources"":null}").Sources.All(x=>x==-1),"invalid bindings do not enable extra providers");
            int reads=0;
            using(var gate=new ManualResetEvent(false))
            using(var sample=new QuotaHub(true,id=>{
                var s=QuotaExample(id);
                if(id==1){
                    int n=Interlocked.Increment(ref reads);
                    if(n==1)gate.WaitOne(3000);
                    s.Balance=n;
                }
                return s;
            })){
                sample.Request(0,true);sample.Request(1,true);
                Require(SpinWait.SpinUntil(()=>Volatile.Read(ref reads)==1&&!sample.Get(0).Busy,2000),"unbinding while a wallet is in flight");
                var untouched=sample.Get(0);
                sample.Forget(1);sample.Request(1,false);
                gate.Set();
                Require(WaitForQuotas(sample,2500)&&reads==2&&sample.Get(1).Data.Balance==2&&sample.Get(0)==untouched,
                    "quick rebind discards the late balance and preserves unrelated cached views");
            }
            CareFixture();Job(0,JobState.Running,"first");Job(1,JobState.Waiting,"second");
            var life=pets[0].Life;
            BuildMenu();
            var prefs=menu.Items.OfType<ToolStripMenuItem>().Single(x=>x.Text=="偏好设置");
            var choices=prefs.DropDownItems.OfType<ToolStripMenuItem>().Single(x=>x.Text=="数据源绑定");
            var dragon=(ToolStripMenuItem)choices.DropDownItems[0];
            dragon.DropDownItems.OfType<ToolStripMenuItem>().Single(x=>x.Text.StartsWith("dsh")&&x.Text.Contains("交换")).PerformClick();
            Require(store.Load().Sources.SequenceEqual(new[]{1,0,2})&&tracks[0].Signal==null&&
                tracks[1].Signal==null&&pets[0].Life==life,"menu swaps occupied sources, persists and keeps life in place");
            ReadSamples();
            Require(Reaction(pets[0])==JobState.Waiting&&Reaction(pets[1])==JobState.Running&&
                !tracks[0].HasCue&&!tracks[1].HasCue,"swapped work overlays without replaying old announcements");
            BindSource(2,-1);
            var pt=pets[2].Feet;
            HoverAt(pets[2],pt);now+=1;HoverAt(pets[2],pt);
            Require(!tip.Visible&&hovered==null&&OffDuty(pets[2]),"offline roommate lives locally without hover");
            SetLink(false);SetLink(true);
            HoverAt(pets[0],pt);now+=1;HoverAt(pets[0],pt);
            Require(tip.Visible&&WaitForQuotas(quotas,2500)&&quotas.Get(1).Data.Balance==26.85m&&
                quotas.Get(0).Data==null&&quotas.Get(2).Data==null,"dragon hover only requests the newly assigned wallet");
            EndHover();OpenBook();PollActivity(1000);
            Require(WaitForQuotas(quotas,2500)&&SpinWait.SpinUntil(()=>!jobs.Busy,2000),"bound sources finish refreshing");
            book.Pulse(true);book.Controls.OfType<Button>().Single(x=>x.Text=="刷新全部").PerformClick();
            Require(WaitForQuotas(quotas,2500)&&SpinWait.SpinUntil(()=>!jobs.Busy,2000)&&
                quotas.Get(2).Data==null&&jobs.Get(2)==ActivityHub.Starting,"poll and manual ledger refresh skip unbound providers");
            book.Pulse(true);book.Refresh();
            using(var img=Art.New(book.Width,book.Height)){
                book.DrawToBitmap(img,new Rectangle(Point.Empty,book.Size));img.Save("bindings.png",ImageFormat.Png);
            }
            BindSource(0,-1);BindSource(1,-1);
            PollActivity(1010);book.Pulse(true);book.Refresh();
            Require(!book.Controls.OfType<Button>().Single(x=>x.Text=="刷新全部").Enabled&&
                Enumerable.Range(0,3).All(i=>jobs.Get(i)==ActivityHub.Starting&&quotas.Get(i).Data==null&&OffDuty(pets[i])),
                "all-offline ledger has no requests, stale balances or work poses");
            using(var img=Art.New(book.Width,book.Height)){
                book.DrawToBitmap(img,new Rectangle(Point.Empty,book.Size));img.Save("offline.png",ImageFormat.Png);
            }
            book.Close();
            BindSource(1,0);BindSource(0,0);
            Require(state.Sources.SequenceEqual(new[]{0,-1,-1}),"offline member may take over a bound source");
            BindSource(1,1);BindSource(2,2);
            Require(store.Load().Sources.SequenceEqual(new[]{0,1,2})&&pets.All(Blank),"restore the default mapping without learning");
        }
    }
}
