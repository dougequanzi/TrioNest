using System;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        int current;
        Gallery gallery;
        void OpenGallery(){
            if(gallery==null||gallery.IsDisposed){
                gallery=new Gallery(art,current);
                var a=Screen.FromPoint(Cursor.Position).WorkingArea;
                gallery.Location=new Point(a.Left+Math.Max(0,(a.Width-gallery.Width)/2),a.Top+Math.Max(0,(a.Height-gallery.Height)/2));
                gallery.Icon=icon;
                gallery.TopMost=true;
                gallery.Show();
            }else{
                gallery.SelectPet(current);
                if(!gallery.Visible)gallery.Show();
                gallery.Activate();
            }
        }
        void SetSocial(bool enabled){
            ResetCare();state.Social=enabled;
            if(!enabled&&Visiting&&!visit.Manual)CancelVisit();
            if(!enabled&&automaticScene)CancelScene();
            if(enabled)nextSocial=now+12;
            Draw();Save();
        }
        void ChangeMode(Mode m){
            CancelVisit();
            if(m==Mode.Focus)PauseWatch("专注模式");
            PauseWork();EndHover();
            CancelScene();state.Mode=m;
            foreach(var p in pets)if(!p.Asleep)p.Stop(now);
            if(m==Mode.Playful)nextAutoChat=now+1200;
            Draw();Save();
        }
        void Pause(int id,bool value){
            var p=pets[id];p.Pref.Paused=value;
            if(value){
                RevokeVisitTraining(id,0);
                if(p.Bedtime||p.AfterWalk=="night")p.Stop(now);
                p.SettleAfter=-1;starChoice[id]=false;
                if(friendChoice==id)friendChoice=-1;
            }
            Save();
        }
        void Forget(int id,int key=0){
            RevokeVisitTraining(id,key);
            var p=pets[id];
            if(key==0){
                if(p.Bedtime||p.AfterWalk=="night")p.Stop(now);
                p.Life.Forget();
            }else{
                if(key==1){
                    p.SettleAfter=-1;
                    if(p.AfterWalk!=null)p.Stop(now);
                }
                if(key==2)starChoice[id]=false;
                if(key==3&&friendChoice==id)friendChoice=-1;
                p.Pref.Habits.Forget(key);
            }
            Save(true);
        }
        void GhostMode(bool value){
            CancelGrabs();EndHover();
            ResetCare();state.Ghost=value;if(value)CancelVisit();
            foreach(var p in pets){
                p.Ghost=value;
                if(value){
                    p.SettleAfter=-1;
                    if(p.Bedtime||p.AfterWalk=="night")p.Stop(now);
                }
            }
            DrawHouse();Save();
        }
        void SetVisible(int id,bool visible){
            if(!visible&&InVisit(pets[id]))CancelVisit();
            if(!visible&&carried==pets[id])CancelGrabs();
            if(!visible){if(grabbed==pets[id])Release(false);LeaveInvite(id);}
            ResetActor(id);EndHover();
            var p=pets[id];
            if(!p.Pref.Inside)CancelScene();
            p.Pref.Hidden=!visible;
            if(!visible){p.Stop(now);p.Hide();}
            else{
                state.Hidden=false;
                if(!Focused&&!p.Pref.Inside)p.Start("greet",now,1.2);
            }
            Draw();Save();
        }
        void SetHidden(bool hidden){
            if(hidden)CancelVisit();
            if(hidden)PauseWatch("已隐藏室友");
            PauseWork();EndHover();
            CancelGrabs();CancelScene();state.Hidden=hidden;
            foreach(var p in pets){
                if(!p.Asleep)p.Stop(now);
                if(hidden)p.Hide();
            }
            if(!hidden&&pets.All(p=>p.Pref.Hidden))foreach(var p in pets)p.Pref.Hidden=false;
            Draw();Save();
        }
        void SetSize(int i){
            CancelGrabs();CancelScene();state.SizeIndex=i;
            foreach(var p in pets)if(!p.Pref.Inside&&!p.Asleep)p.Stop(now);
            ResizePets(false);Draw();Save();
        }
        void Solo(int i,string act) {
            if(InVisit(pets[i]))CancelVisit();
            if(act=="sleep")LeaveInvite(i);
            var p=pets[i];
            if(!p.Pref.Inside)CancelScene();
            p.Stop(now);
            if(!Present(p))ResetActor(i);
            state.Hidden=false;p.Pref.Hidden=false;
            p.Start(act,now,act=="eat"||act=="personal"?6:act=="work"?16:act=="sit"?30:2);
            if(act=="greet")p.Jump=now;
            if(act=="sit"||act=="work")p.ProtectedUntil=p.Until;
            Draw();Save();
        }
        void Together(string act){
            CancelScene();
            foreach(var p in pets.Where(Shown)){
                if(!WillPlay(p))continue;
                p.Stop(now);p.Start(act,now,6+.3*p.Id);
                if(act=="personal")p.NextPersonal=now+rng.Next(75,135);
            }
            Draw();
        }
        void Rehearse(){
            if(Focused)return;
            CancelScene();
            foreach(var p in pets.Where(Shown)){
                p.Stop(now);
                p.Start("rehearsal",now,5);
            }
            Draw();
        }
        void SleepAll(bool sleep){
            if(sleep)EndWatch();
            CancelScene();
            foreach(var p in pets.Where(Shown)){
                p.Stop(now);
                if(sleep)p.Start("sleep",now,0);
                else if(!Focused)p.Start("greet",now,1.1);
            }
            Draw();
        }
        string Mood(int i){
            var p=pets[i];
            if(!Present(p))return "休息中";
            if(p.Pref.Inside)return "在家 · "+InsideMood(p);
            if(p.OnDuty!=JobState.Unknown)return WorkArt.Label(p.OnDuty);
            if(Watching(p))return "陪看中";
            switch(p.Act){
                case "journey":return trip!=null&&trip.Home?"回家路上":"出门中";
                case "work":case "rush":return "努力赶稿";
                case "pass":return "传星星";
                case "walk":return p==visitor?"去找室友":p.AfterWalk!=null?"回去歇一会儿":"散散步";
                case "duet":return scene=="read"?"一起看书":scene=="share"?"分享米饭":scene=="light"?"留颗晚安星":"星星恶作剧";
                case "personal":return Gallery.Signature[i];
                case "idle":if(Focused)return "安静看书";return p.Life.Mood();
                case "eat":return "开心干饭";
                case "rehearsal":return "睡前彩排";
                case "sleepy":return p.WaitingCue?"等你摸头":"有点困了";
                case "nap":case "sleep":return "做着好梦";
                case "greet":return "见到你啦";
                case "sit":return "坐一会儿";
                case "chat":return "聊得正欢";
                default:return p.Life.Mood();
            }
        }
        bool CanTheatre(){return !away&&!Focused&&pets.All(p=>Shown(p)&&WillPlay(p));}
        void Notebook(){
            EndHover();
            if(book!=null&&!book.IsDisposed&&book.Visible)book.Hide();
            if(journal==null||journal.IsDisposed){
                journal=new Journal(art,Mood,Summary,Detail,i=>pets[i].Pref.Paused,Pause,Forget,
                                    i=>Solo(i,"eat"),i=>Solo(i,"greet"),i=>pets[i].Life,i=>pets[i].Pref.Entries(),
                                    (id,key)=>pets[id].Pref.Recorded(key,LocalDay),CanTheatre,()=>Theatre(false),id=>{current=id;OpenBook();},current);
                var a=Screen.FromPoint(Cursor.Position).WorkingArea;
                journal.Location=new Point(a.Left+(a.Width-journal.Width)/2,a.Top+Math.Max(0,(a.Height-journal.Height)/2));
                journal.Icon=icon;
                journal.TopMost=true;
                journal.Show();
            }else{
                journal.SelectPet(current);
                if(!journal.Visible)journal.Show();
                journal.Activate();
            }
        }
        static ToolStripMenuItem Item(ToolStripItemCollection list,string text,Action action,bool tick=false,bool enabled=true){
            var item=new ToolStripMenuItem(text){Checked=tick,Enabled=enabled};
            if(action!=null)item.Click+=delegate{action();};
            list.Add(item);return item;
        }
        void BuildMenu(){
            while(menu.Items.Count>0)menu.Items[0].Dispose();
            var list=menu.Items;
            int id=current;var p=pets[id];
            bool some=pets.Any(Shown), all=CanTheatre();
            Item(list,"生活手账   /   "+Art.Names[id],Notebook);
            Item(list,"工作手账",OpenBook);
            WatchMenu(list);
            Item(list,"动作图鉴",OpenGallery);
            AddHomeMenu(Item(list,"同居屋    /    在家 "+pets.Count(q=>q.Pref.Inside)+" 位",null).DropDownItems);
            var own=Item(list,"和"+Art.Names[id]+"玩",null).DropDownItems;
            Item(own,p.Pref.Inside?"叫她出来":"回家",()=>{if(p.Pref.Inside)CallOutside(p);else ComeHome(p);},false,Present(p)&&!away&&!BusyDoor);
            Item(own,"打个招呼",()=>Solo(id,"greet"));
            Item(own,"请她吃饭",()=>Solo(id,"eat"));
            Item(own,"陪我工作",()=>Solo(id,"work"));
            Item(own,Gallery.Signature[id],()=>Solo(id,"personal"));
            Item(own,"坐一会儿",()=>Solo(id,"sit"));
            Item(own,p.Asleep?"叫醒她":"让她睡觉",()=>Solo(id,p.Asleep?"greet":"sleep"));
            own.Add(new ToolStripSeparator());
            Item(own,"固定在这里",delegate{
                p.Pref.Pinned=!p.Pref.Pinned;
                if(p.Pref.Pinned){if(p==visitor)CancelScene();if(p.Act=="walk")p.Stop(now);p.Place(p.X,p.Y,p.Area,p.BodyHeight,true);}
                Save();
            },p.Pref.Pinned,!p.Pref.Inside);
            Item(own,Present(p)?"隐藏她":"显示她",()=>SetVisible(id,!Present(p)));
            var invite=Item(list,"邀请室友",null,false,!Focused&&Shown(p)&&WillPlay(p)).DropDownItems;
            foreach(var other in pets.Where(q=>q!=p)){
                int k=other.Id;
                if(invite.Count>0)invite.Add(new ToolStripSeparator());
                bool can=CanInvite(p,other);
                Item(invite,"和"+Art.Names[k]+"传星星",()=>Invite(id,k,"pass"),false,can);
                Item(invite,"分一碗饭给"+Art.Names[k],()=>Invite(id,k,"share"),false,can);
                Item(invite,"和"+Art.Names[k]+"一起看书",()=>Invite(id,k,"read"),false,can);
                if(id==2&&k==0)Item(invite,"拿星星逗"+Art.Names[0],()=>Invite(id,k,"tease"),false,can);
            }
            var play=Item(list,"一起玩",null,false,some&&!Focused).DropDownItems;
            Item(play,"传星星   /   这一球，轻一点",()=>Stars(false),false,pets.Any(b=>Shown(b)&&!b.Asleep&&!b.SleepCue));
            bool awake=pets.Any(b=>Shown(b)&&!b.Asleep&&!b.SleepCue);
            Item(play,"一起干饭",()=>Together("eat"),false,awake);
            Item(play,"各忙各的",()=>Together("personal"),false,awake);
            Item(play,"情绪彩排",OpenEmotions);
            Item(play,"工作互动彩排",OpenStudio);
            Item(play,"睡前彩排   /   不记入习惯",Rehearse);
            Item(play,"来段小剧场",()=>Theatre(false),false,all);
            Item(play,"现场催更！",()=>Theatre(true),false,all);
            Item(list,pets.Any(x=>Shown(x)&&x.Asleep)?"一起起床":"一起睡觉",delegate{
                SleepAll(!pets.Any(x=>Shown(x)&&x.Asleep));
            },false,some);
            list.Add(new ToolStripSeparator());
            var modes=Item(list,"偏好设置",null).DropDownItems;
            Preferences(modes);
            list.Add(new ToolStripSeparator());
            Item(list,"召回右下角",Summon);
            Item(list,state.Hidden?"恢复显示":"暂时隐藏",()=>SetHidden(!state.Hidden));
            Item(list,"退出同居屋",ExitThread);
        }
        void Preferences(ToolStripItemCollection modes){
            Item(modes,"安静陪伴",()=>ChangeMode(Mode.Quiet),state.Mode==Mode.Quiet);
            Item(modes,"活泼   /   偶尔聊天",()=>ChangeMode(Mode.Playful),state.Mode==Mode.Playful);
            Item(modes,"专注   /   安静看书",()=>ChangeMode(Mode.Focus),Focused);
            modes.Add(new ToolStripSeparator());
            var size=Item(modes,"桌宠大小",null).DropDownItems;
            for(int i=0;i<3;i++){
                int k=i;Item(size,new[]{"小团子","标准","放大"}[k]+"    "+sizes[k],()=>SetSize(k),k==state.SizeIndex);
            }
            var visible=Item(modes,"显示室友",null).DropDownItems;
            foreach(var member in pets){
                int k=member.Id;Item(visible,Art.Names[k],()=>SetVisible(k,!Present(member)),Present(member));
            }
            modes.Add(new ToolStripSeparator());
            Item(modes,"室友主动互动",()=>SetSocial(!state.Social),state.Social,!Focused);
            Item(modes,"自由散步",delegate{
                state.Roam=!state.Roam;
                if(visitor!=null)CancelScene();
                foreach(var other in pets)if(other.Act=="walk")other.Stop(now);
                Save();
            },state.Roam,!Focused);
            AddBindings(modes);
            Item(modes,"额度联动",()=>SetLink(!state.LinkQuota),state.LinkQuota);
            Item(modes,"工作状态联动",()=>ToggleActivity(!state.LinkActivity),state.LinkActivity);
            Item(modes,"工作时互相关照",()=>SetCare(!state.WorkCare),state.WorkCare,state.LinkActivity&&state.Social);
            Item(modes,"悬停显示卡片",()=>SetHover(!state.HoverQuota),state.HoverQuota,state.LinkQuota||state.LinkActivity);
            Item(modes,"全屏自动避让",()=>SetAvoid(!state.AvoidFullscreen),state.AvoidFullscreen);
            Item(modes,"鼠标穿透   /   托盘恢复",()=>GhostMode(!state.Ghost),state.Ghost);
            AppendUtilities(modes);
        }
    }
}
