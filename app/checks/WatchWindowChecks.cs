using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        void CheckWatchWindow(){
            // Only sample captions, with no associated HWND or frame source.
            var list=new List<WatchChoice>{
                new WatchChoice(null,"星光放映室  ·  窗边的小宇宙",new Rectangle(104,62,1280,720)),
                new WatchChoice(null,"我的动画练习  ·  预览",new Rectangle(270,188,960,540)),
                new WatchChoice(null,"星光放映室  ·  窗边的小宇宙",new Rectangle(1430,94,1024,576)),
                new WatchChoice(null,"雨声与晚风",new Rectangle(-960,20,900,508))
            };
            var initial=new[]{true,true,true};
            using(var picker=new WatchPicker(art,null,initial,list)){
                picker.Show();
                var all=picker.Controls.OfType<Button>().ToArray();
                Func<string,Button> key=s=>all.Single(x=>x.Text==s);
                var confirm=key("授权并开始陪看");
                Require(!confirm.Enabled&&!key("上一页").Enabled&&key("下一页").Enabled,"consent requires an explicit window choice");
                Require(WatchWindow.Inspect(IntPtr.Zero)==null&&WatchWindow.Inspect(picker.Handle)==null,
                    "reject absent targets and TrioNest's own windows");
                key(list[1].Caption).PerformClick();
                Require(confirm.Enabled&&picker.Target==null,"selecting a row alone does not authorize capture");
                var option=picker.Controls.OfType<CheckBox>().Single();
                Require(option.Enabled&&!option.Checked&&!picker.AllowFullscreen,"fullscreen permission defaults off");
                option.Checked=true;
                Require(!picker.AllowFullscreen,"checking a box alone does not authorize a session");
                SavePanel(picker,"watch-picker.png");
                all.First(b=>b.Text==list[0].Caption).PerformClick();
                Require(!option.Checked,"switching windows drops the fullscreen choice");
                key(list[1].Caption).PerformClick();
                picker.SetAvailability((id,rect)=>id==1?"已隐藏":"在其他屏");
                Require(!confirm.Enabled&&Art.Names.All(name=>!key(name).Enabled),"no silent capture when all viewers are hidden or on another display");
                picker.SetAvailability(null);
                foreach(var name in Art.Names)key(name).PerformClick();
                Require(!confirm.Enabled&&initial.All(x=>x),"consent requires one or more viewers and cannot mutate caller preferences");
                key(Art.Names[0]).PerformClick();key("下一页").PerformClick();
                Require(!confirm.Enabled&&key("上一页").Enabled&&key(list[3].Caption).Visible,"page change invalidates prior choice");
                key(list[3].Caption).PerformClick();key("刷新").PerformClick();
                Require(!confirm.Enabled&&picker.Target==null,"refresh drops stale authorization");
                foreach(float z in new[]{1f,1.25f,1.5f,2f}){
                    picker.Reflow(new Rectangle(0,0,1050,724),z,Point.Empty);
                    Require(picker.Controls.Cast<Control>().Where(c=>c.Visible).All(c=>picker.ClientRectangle.Contains(c.Bounds)),"window selector controls fit "+z+"x");
                }
                picker.Close();
            }
            var identical=new List<WatchChoice>{list[0],new WatchChoice(null,list[0].Caption,list[0].Bounds)};
            using(var duplicate=new WatchPicker(art,null,initial,identical)){
                duplicate.Show();
                var keys=duplicate.Controls.OfType<Button>();
                keys.First(b=>b.Text==list[0].Caption).PerformClick();
                Require(!keys.Single(b=>b.Text=="授权并开始陪看").Enabled,
                    "indistinguishable captions and positions cannot be authorized by guesswork");
                duplicate.Close();
            }
            using(var empty=new WatchPicker(art,null,initial,new List<WatchChoice>())){
                empty.Show();
                Require(!empty.Controls.OfType<Button>().Single(b=>b.Text=="授权并开始陪看").Enabled,
                    "empty list cannot authorize capture or select a desktop");
                empty.Close();
            }
        }
    }
}
