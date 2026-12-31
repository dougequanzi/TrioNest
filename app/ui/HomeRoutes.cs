using System;
using System.Drawing;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        HomeRoutes routes;
        bool restoreRoutes;
        void OpenRoutes(){
            if(away||ended)return;
            CancelTrip();CloseDoorCard();EndHover();
            if(routes==null||routes.IsDisposed){
                routes=new HomeRoutes(art,state.Pets,TravelStatus,delegate{
                    nextTravel=now+2;Save();
                });
                var a=Screen.FromPoint(Cursor.Position).WorkingArea;
                routes.Location=new Point(a.Left+(a.Width-routes.Width)/2,a.Top+(a.Height-routes.Height)/2);
                routes.Icon=icon;routes.TopMost=true;
            }
            if(!routes.Visible)routes.Show();
            routes.Activate();
        }
        string TravelStatus(int id){
            var p=pets[id];
            string where=p.Pref.Inside?"在家":"桌面";
            if(!Present(p))return "已隐藏";
            if(watchInvited!=null&&watchInvited[id])return "留在陪看席";
            var plan=p.Pref.Travel;
            if(plan.Mode==HomePlan.Manual)return where;
            var utc=TravelUtc;
            if(plan.Held(utc))return "手动优先 "+Math.Ceiling((plan.HoldUntil-utc.Ticks)/(double)TimeSpan.TicksPerMinute)+" 分";
            string block=TravelBlock(p,!p.Pref.Inside,false);
            if(block!=null)return block;
            return ClearDoor(p)?where:"等门口露出来";
        }
    }

    internal sealed class HomeRoutes:PaperForm {
        readonly Art art;
        readonly Member[] members;
        readonly Func<int,string> read;
        readonly Action save;
        readonly Timer pulse=new Timer{Interval=1500};
        readonly WorkButton[] modes=new WorkButton[3];
        readonly int[] selected=new int[3];
        readonly ContextMenuStrip choices=new ContextMenuStrip();
        readonly CheckBox[] overtime=new CheckBox[3];
        readonly DateTimePicker[] enter=new DateTimePicker[3],leave=new DateTimePicker[3];
        readonly string[] status=new string[3];
        readonly Color accent=Color.FromArgb(96,79,152);
        Font controlFace;
        static readonly string[] labels={"听我安排","只提醒我","困了自己回家","按作息往返"};
        static string Trigger(int mode){
            if(mode==HomePlan.Manual)return "手动进出";
            if(mode==HomePlan.Daily)return null;
            return "精力 ≤ 30 或 22:00～03:00";
        }
        internal HomeRoutes(Art art,Member[] members,Func<int,string> read,Action save){
            this.art=art;this.members=members;this.read=read;this.save=save;
            Text="三小只同居屋    回家的路";
            AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.Manual;
            FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=MinimizeBox=ShowIcon=false;
            BackColor=LedgerPaint.Paper;DoubleBuffered=true;
            Canvas(648,504);
            for(int i=0;i<3;i++)AddRow(i);
            var cancel=Key("取消",406,88,false);
            cancel.Click+=delegate{Close();};CancelButton=cancel;
            var ok=Key("保存安排",504,124,true);
            ok.Click+=delegate{if(Apply())Close();};AcceptButton=ok;
            pulse.Tick+=delegate{RefreshStatus();};
            VisibleChanged+=delegate{pulse.Enabled=Visible;};
            LayoutTiles();LayoutReady();RefreshStatus();
        }
        void RefreshStatus(){
            for(int i=0;i<3;i++){
                string next=read(i);
                if(status[i]!=next){status[i]=next;Invalidate();}
            }
        }
        WorkButton Key(string text,int x,int w,bool strong){
            var button=new WorkButton{Text=text,Strong=strong,BackColor=BackColor,Cursor=Cursors.Hand};
            Controls.Add(button);PlaceControl(button,x,449,w,38);return button;
        }
        protected override void LayoutTiles(){
            var old=controlFace;
            controlFace=new Font("Microsoft YaHei UI",14*zoom,GraphicsUnit.Pixel);
            Font=controlFace;
            choices.Font=controlFace;
            if(old!=null)old.Dispose();
        }
        DateTimePicker Clock(int minutes,int x,int y,string name){
            var c=new DateTimePicker{Format=DateTimePickerFormat.Custom,CustomFormat="HH:mm",
                ShowUpDown=true,Value=DateTime.Today.AddMinutes(minutes),AccessibleName=name};
            c.ValueChanged+=delegate{Invalidate();};
            Controls.Add(c);PlaceControl(c,x,y,85,30);return c;
        }
        void AddRow(int i){
            int y=87+98*i;var plan=members[i].Travel;
            string name=Art.Names[i];
            var key=new WorkButton{BackColor=Color.White,AccessibleName=name+"的安排",Cursor=Cursors.Hand};
            modes[i]=key;selected[i]=plan.Mode;
            Controls.Add(key);PlaceControl(key,182,y+8,142,36);
            key.Click+=delegate{
                while(choices.Items.Count>0)choices.Items[0].Dispose();
                for(int k=0;k<labels.Length;k++){
                    int index=k;
                    var item=new ToolStripMenuItem(labels[k]){Checked=selected[i]==k};
                    item.Click+=delegate{Choose(i,index);};
                    choices.Items.Add(item);
                }
                choices.Show(key,new Point(0,key.Height));
            };
            enter[i]=Clock(plan.ReturnAt,340,y+13,name+"回家时间");
            leave[i]=Clock(plan.LeaveAt,441,y+13,name+"出门时间");
            overtime[i]=new CheckBox{Checked=plan.Overtime,BackColor=Color.White,
                AccessibleName=name+"允许加班回家",Text="允许"};
            Controls.Add(overtime[i]);PlaceControl(overtime[i],552,y+11,68,29);
            overtime[i].CheckedChanged+=delegate{Invalidate();};
            Choose(i,plan.Mode);
        }
        internal void Choose(int i,int m){
            selected[i]=m;
            modes[i].Text=labels[m]+"   ▾";
            modes[i].AccessibleName=Art.Names[i]+"的安排，"+labels[m];
            modes[i].AccessibleDescription=Trigger(m);
            enter[i].Visible=leave[i].Visible=m==HomePlan.Daily;
            enter[i].Enabled=leave[i].Enabled=m==HomePlan.Daily;
            overtime[i].Enabled=m>=HomePlan.Tired;
            Invalidate();
        }
        static int Minute(DateTimePicker c){return c.Value.Hour*60+c.Value.Minute;}
        bool InvalidRow(int i){return enter[i].Enabled&&Minute(enter[i])==Minute(leave[i]);}
        internal bool Apply(){
            for(int i=0;i<3;i++)if(InvalidRow(i)){leave[i].Focus();Invalidate();return false;}
            for(int i=0;i<3;i++){
                var plan=members[i].Travel;
                plan.Mode=selected[i];
                if(Minute(enter[i])!=Minute(leave[i])){
                    plan.ReturnAt=Minute(enter[i]);plan.LeaveAt=Minute(leave[i]);
                }
                plan.Overtime=overtime[i].Enabled&&overtime[i].Checked;
            }
            save();return true;
        }
        string Describe(int i){
            switch(selected[i]){
                case HomePlan.Hint:return "她会亮一下门灯，等你带她回家。";
                case HomePlan.Tired:return overtime[i].Checked?"她会自己回家，连续工作满 20 分钟也能回家。":"她会自己回家，等你叫她出门。";
                case HomePlan.Daily:
                    if(InvalidRow(i))return "回家和出门时间不能相同，请调整。";
                    return enter[i].Value.ToString("HH:mm")+" 回家，"+
                        (Minute(enter[i])>Minute(leave[i])?"次日 ":"当天 ")+leave[i].Value.ToString("HH:mm")+
                        " 出门。"+(overtime[i].Checked?"忙满 20 分钟也能回家。":"忙完再走。");
                default:return "由你决定什么时候回家、什么时候出门。";
            }
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);var g=e.Graphics;LedgerPaint.Prepare(g,zoom);
            LedgerPaint.Label(g,"回家的路",22,LedgerPaint.Ink,19,9,142,36,true);
            LedgerPaint.Right(g,"按电脑本地时间  ·  每天重复",13,LedgerPaint.Muted,324,12,304,32);
            LedgerPaint.Label(g,"室友",14,LedgerPaint.Muted,38,51,112,30,true);
            LedgerPaint.Label(g,"我的安排",14,LedgerPaint.Muted,184,51,140,30,true);
            LedgerPaint.Label(g,"触发条件或作息（回家 → 出门）",13,LedgerPaint.Muted,339,51,202,30,true);
            LedgerPaint.Label(g,"加班回家",14,LedgerPaint.Muted,545,51,88,30,true);
            for(int i=0;i<3;i++){
                int y=87+98*i;
                LedgerPaint.Fill(g,LedgerPaint.Track,16,y+2,616,86,24);
                LedgerPaint.Fill(g,Color.White,16,y,616,86,24);
                art.Draw(g,i,"sit",57,y+77,69);
                LedgerPaint.Label(g,Art.Names[i],16,accent,97,y+11,81,29,true);
                LedgerPaint.Label(g,status[i],12,LedgerPaint.Muted,91,y+41,89,29);
                LedgerPaint.Label(g,Trigger(selected[i]),14,LedgerPaint.Muted,340,y+11,198,32);
                LedgerPaint.Label(g,Describe(i),13,InvalidRow(i)?LedgerPaint.Alert:LedgerPaint.Muted,181,y+46,440,28);
            }
            LedgerPaint.Label(g,"手动挪动或进出后，15 分钟内听你的。陪看中不离席，专注时不出发。",14,LedgerPaint.Ink,21,379,608,29,true);
            LedgerPaint.Label(g,"需要开启自由散步、解除固定，并让小屋在同一屏幕露出门口。",13,LedgerPaint.Muted,21,405,608,28);
            LedgerPaint.Label(g,"保存后生效，工作中默认等收工。",13,accent,21,449,370,38);
        }
        protected override void Dispose(bool disposing){
            if(disposing){pulse.Dispose();choices.Dispose();if(controlFace!=null)controlFace.Dispose();}
            base.Dispose(disposing);
        }
    }
}
