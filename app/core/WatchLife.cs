using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        EmotionEngine.LiveRoom watchLife;
        WatchSeats watchSeats;

        void BeginWatchLife(){
            ClearWatchLife();
            watchLife=new EmotionEngine.LiveRoom();watchSeats=new WatchSeats();
        }
        void ClearWatchLife(){
            watchLife=null;watchSeats=null;
            viewedCue=null;highlight=null;highlightUntil=0;
            if(pets!=null)foreach(var p in pets)p.ClearWatching();
        }
        void LeaveWatchLife(int id){
            if(watchLife==null)return;
            watchLife.Leave(id);
            pets[id].ClearWatching();
        }
        bool Watching(Pet p){return watchLife!=null&&p.WatchPose!=null&&p.Free;}

        // Keep one temporary render origin per pet. Neither the simulation's feet
        // nor the user's saved position ever move to accommodate a movie.
        static Rectangle WatchFootprint(Point feet,int h){
            int half=(int)Math.Ceiling(.56*h);
            return new Rectangle(feet.X-half,feet.Y-(int)Math.Ceiling(h*1.12),2*half,(int)Math.Ceiling(h*1.12));
        }
        // Plan the three seats together. A valid placement is held for the
        // invitation, even while a bystander moves elsewhere on the screen.
        sealed class WatchSeats {
            struct Option {
                internal Point Feet;
                internal Rectangle Box;
                internal double Cost;
            }
            internal readonly Point[] Home=new Point[3],At=new Point[3];
            internal readonly int[] Height=new int[3];
            readonly Rectangle[] original=new Rectangle[3],placed=new Rectangle[3];
            readonly Point[] trial=new Point[3];
            readonly List<Option>[] slots={new List<Option>(),new List<Option>(),new List<Option>()};
            int visible,moving=-1;
            Rectangle area,window,captions;
            double best;

            bool Current(Rectangle screen,Rectangle bounds,int shown,int movable){
                if(screen!=area||bounds!=window||moving!=movable||visible!=shown)return false;
                bool changed=false;
                for(int i=0;i<3;i++){
                    if((shown&(1<<i))==0)continue;
                    var box=WatchFootprint(Home[i],Height[i]);
                    if(box==original[i])continue;
                    if((moving&(1<<i))!=0||best==double.MaxValue)return false;
                    for(int j=0;j<3;j++)
                        if((moving&(1<<j))!=0&&box.IntersectsWith(WatchFootprint(At[j],Height[j])))return false;
                    changed=true;
                }
                if(changed)for(int i=0;i<3;i++)if((moving&(1<<i))==0){
                    original[i]=WatchFootprint(Home[i],Height[i]);At[i]=Home[i];
                }
                return true;
            }
            void Add(int id,int x,int y,double penalty){
                var feet=new Point(x,y);
                var box=WatchFootprint(feet,Height[id]);
                if(!area.Contains(box))return;
                foreach(var other in slots[id])if(other.Feet==feet)return;
                // If the estimated band is too wide, protect its centre first.
                if(box.IntersectsWith(captions)){
                    int depth=Math.Min(box.Right-captions.Left,captions.Right-box.Left);
                    penalty+=10+20.0*depth/area.Width;
                }
                // Squared travel breaks ties in favour of the original left-to-right order.
                double dx=(double)(x-Home[id].X)/area.Width,dy=(double)(y-Home[id].Y)/area.Height;
                penalty+=dx*dx+dy*dy;
                slots[id].Add(new Option{Feet=feet,Box=box,Cost=penalty});
            }
            void Propose(int id){
                slots[id].Clear();
                var home=Home[id];
                var box=original[id];
                int half=box.Width/2,gap=Math.Max(4,Height[id]/32);
                int floor=area.Bottom-gap,left=area.Left+half+gap,right=area.Right-half-gap;
                int pitch=box.Width+gap;
                Add(id,home.X,home.Y,0);
                // Prefer a clear space below the window or at either side.
                if(floor-box.Height>=captions.Bottom)Add(id,home.X,floor,0);
                Add(id,captions.Left-half-gap,floor,0);
                Add(id,captions.Right+half+gap,floor,0);
                for(int n=0;n<3;n++){
                    Add(id,left+n*pitch,floor,0);
                    Add(id,right-n*pitch,floor,0);
                    // A fixed roommate may block only part of a row.
                    if(n==id||(visible&(1<<n))==0)continue;
                    Add(id,original[n].Left-half-gap,floor,0);
                    Add(id,original[n].Right+half+gap,floor,0);
                }
                // A second row is a last resort, always against a side edge.
                int above=Math.Min(captions.Top-gap,floor-box.Height-gap);
                Add(id,left,above,300);Add(id,right,above,300);
                slots[id].Sort((a,b)=>a.Cost.CompareTo(b.Cost));
            }
            void Search(int id,double cost,int occupied){
                if(cost>=best)return;
                if(id==3){best=cost;Array.Copy(trial,At,3);return;}
                if((moving&(1<<id))==0){Search(id+1,cost,occupied);return;}
                foreach(var slot in slots[id]){
                    if(cost+slot.Cost>=best)break;
                    bool taken=false;
                    for(int j=0;j<3;j++)if((occupied&(1<<j))!=0&&slot.Box.IntersectsWith(placed[j])){
                        taken=true;break;
                    }
                    if(taken)continue;
                    placed[id]=slot.Box;trial[id]=slot.Feet;
                    Search(id+1,cost+slot.Cost,occupied|(1<<id));
                }
            }
            internal bool Arrange(Rectangle screen,Rectangle bounds,int shown,int movable){
                captions=Rectangle.FromLTRB(bounds.Left+bounds.Width/10,bounds.Top+bounds.Height*3/4,
                    bounds.Right-bounds.Width/10,bounds.Bottom);
                // Never reorganize safe neighbours. Their padded rectangles
                // can already touch when the user sits them close together.
                for(int i=0;i<3;i++)if((movable&(1<<i))!=0&&
                    !WatchFootprint(Home[i],Height[i]).IntersectsWith(captions))movable&=~(1<<i);
                if(Current(screen,bounds,shown,movable))return false;
                visible=shown;moving=movable;area=screen;window=bounds;
                // If no joint layout fits, preserve the user's original positions.
                for(int i=0;i<3;i++){
                    At[i]=trial[i]=Home[i];
                    placed[i]=original[i]=WatchFootprint(Home[i],Height[i]);
                }
                for(int i=0;i<3;i++)if((moving&(1<<i))!=0)Propose(i);
                best=double.MaxValue;
                Search(0,0,shown&~movable);
                return true;
            }
        }
        void WatchLifeTick(WatchCue cue,bool[] invited,Rectangle bounds,double seconds){
            if(watchLife==null||cue==null)return; // Worker has not sampled its first frame yet.
            if(cue.Kind==WatchKind.Invalid||Focused||away||state.Hidden||bounds.Width<1||bounds.Height<1){
                ClearWatchLife();return;
            }
            var screen=Screen.FromRectangle(bounds).WorkingArea;
            ObserveCue(cue,screen,seconds);
            int visible=0,moving=0,pressed=-1;
            foreach(var p in pets){
                int bit=1<<p.Id;
                if(SameWatchDisplay(p.WorkArea,screen)&&Shown(p))visible|=bit;
                watchSeats.Home[p.Id]=p.Feet;
                watchSeats.Height[p.Id]=p.BodyHeight;
                // Freeze the seating plan while moving a viewer. The engine still
                // decays her mood and skips cues that arrived under the pointer.
                if(grabbed==p&&invited[p.Id]&&Shown(p)&&
                   (p.Held?SameWatchDisplay(dragStartArea,screen):Watching(p)&&OffDuty(p)&&SameWatchDisplay(p.WorkArea,screen))){
                    pressed=p.Id;
                    continue;
                }
                if(WatchExclusion(p,invited,screen)!=null){
                    LeaveWatchLife(p.Id);
                    continue;
                }
                if(CanMove(p))moving|=bit;
                if(p.WatchPose==null)p.WatchPose="watch_up";
                watchLife.Enter(p.Id);
            }
            // Apply pending geometry only after the gesture ends.
            if(pressed<0){
                watchSeats.Arrange(screen,bounds,visible,moving);
                foreach(var p in pets)if(Watching(p)){
                    var at=watchSeats.At[p.Id];
                    p.WatchOffset=new Size(at.X-p.Feet.X,at.Y-p.Feet.Y);
                }
            }
            watchLife.Step(pets,cue,seconds,state.Social,scene==null&&!menu.Visible&&grabbed==null&&
                !NeedsAttention()&&speaker<0,state.Mode==Mode.Playful,pressed,bounds);
        }
    }
}
