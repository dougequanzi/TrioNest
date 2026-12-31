using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Nest {
    internal sealed class Pet : Layer {
        internal readonly int Id;
        internal readonly Member Pref;
        internal int BodyHeight;
        internal JobState OnDuty;
        internal double WorkBegan;
        internal float ScaleFactor;
        internal Rectangle WorkArea;
        internal string Act="idle",Pose="idle",Expression="idle";
        // A viewing overlay never becomes a life action, reward, or saved location.
        internal string WatchPose,WatchCloud;
        internal Size WatchOffset;
        internal bool WatchMoved;
        internal float WatchLift;
        internal int WatchShake;
        string drawnCloud;
        int drawnShake,drawnBreath;
        bool drawnBlink;
        internal Point JourneyFeet;
        internal Point DisplayFeet {get{return Act=="journey"?JourneyFeet:WatchPose!=null&&Free?Feet+WatchOffset:Feet;}}
        internal void ClearWatching(){
            WatchMoved=false;WatchPose=WatchCloud=null;WatchOffset=Size.Empty;WatchLift=0;WatchShake=0;
        }
        internal double NextPersonal, ProtectedUntil, WantsPlay;
        internal double SettleAfter=-1;
        internal string AfterWalk;
        double lastPat=-10;
        int patCount;
        internal const float HalfSpan=.61f; // outstretched wing and cloud at left edge
        static readonly string[][] responses={
            new[]{"happy","confused","pout_shy","laugh_big"},
            new[]{"happy","pout_shy","confused","laugh_big"},
            new[]{"happy","laugh_big","confused","pout_shy"}
        };
        internal string Touch(double now){
            if(now-lastPat>1.6)patCount=0;
            lastPat=now;
            return responses[Id][patCount++%4];
        }
        internal double Began,Until,Next,Blink,Jump=-10,Love=-10,NextNight;
        internal float X,Y,Target;
        internal bool MovingLeft, Held, Bedtime;
        internal Point Feet {get{return new Point((int)Math.Round(X),(int)Math.Round(Y));}}
        internal Rectangle Area {get{return Screen.FromPoint(Feet).WorkingArea;}}
        internal Point Bubble {get;private set;}
        RectangleF hitBounds;
        float hitAngle;
        int pivotY;
        // The board contains rotated pixels already. Convert only the manifest bounds
        // back to local coordinates; decorative hearts, sleep letters and bubbles are not buttons.
        internal bool Hit(Point pt){
            if(Ghost || board==null || pt.X<0 || pt.Y<0 || pt.X>=board.Width || pt.Y>=board.Height)return false;
            float dx=pt.X-board.Width*.5f, dy=pt.Y-pivotY;
            double c=Math.Cos(hitAngle),s=Math.Sin(hitAngle);
            return hitBounds.Contains((float)(dx*c+dy*s),(float)(dy*c-dx*s)+pivotY)
                && board.GetPixel(pt.X,pt.Y).A>=128;
        }
        protected override void WndProc(ref Message msg){
            const int HitTest=0x84;
            if(msg.Msg==HitTest && !Capture && board!=null){
                long raw=msg.LParam.ToInt64();
                Point pt=PointToClient(new Point((short)raw,(short)(raw>>16)));
                if(!Hit(pt)){msg.Result=new IntPtr(-1);return;}
            }
            base.WndProc(ref msg);
        }
        internal bool SleepCue {get{return Act=="sleepy"||Act=="rehearsal";}}
        internal bool WaitingCue {get{return Act=="rehearsal"||(Bedtime&&Life.Waiting);}}
        internal bool Asleep {get{return Act=="sleep"||Act=="nap";}}
        internal bool Free {get{return !Held&&!Bedtime&&(Act=="idle"||Act=="sit");}}
        internal Life Life {get{return Pref.Life;}}
        Bitmap board;
        int lastId=-1;
        string lastPose;
        Point lastPos;
        internal Pet(int i,Member pref) {
            Id=i;Pref=pref; Text="同居屋  "+Art.Names[i];Cursor=Cursors.Hand;
            Blink=1.65+i*1.07;Next=7+3*i;NextPersonal=Next;NextNight=18+i*14;
        }
        internal void Start(string action,double now,double seconds) {
            if(action!="idle")ClearWatching();
            AfterWalk=null;SettleAfter=-1;ProtectedUntil=0;
            Act=action;Expression="idle";Began=now; Until=now+seconds;
            if(action!="walk")Target=X;
        }
        internal void Stop(double now) {
            if(Bedtime){Life.CancelNight();Bedtime=false;}
            Start("idle",now,0); Next=now+11+Id*3;
        }
        internal void DragAt(Point feet){
            X=Target=feet.X;Y=feet.Y;
        }
        internal static Point Landing(float x,float y,Rectangle area,int h){
            float dx=Math.Min(area.Width*.49f,h*HalfSpan);
            return Point.Round(new PointF(Math.Max(area.Left+dx,Math.Min(area.Right-dx,x)),
                Math.Max(area.Top+Math.Min(area.Height-3,(int)(h*1.11)+2),Math.Min(area.Bottom-3,y))));
        }
        internal void Place(float x,float y,Rectangle area,int h,bool remember) {
            float dx=Math.Min(area.Width*.49f,h*HalfSpan);
            X=Math.Max(area.Left+dx,Math.Min(area.Right-dx,x));
            Y=Math.Max(area.Top+Math.Min(area.Height-3,(int)(h*1.11)+2),Math.Min(area.Bottom-3,y));
            if(remember){
                Pref.X=Feet.X;Pref.Y=Feet.Y;Pref.Placed=true;
                Pref.Desktop.Pin(Screen.FromPoint(Feet).DeviceName,area,new Rectangle(Feet,new Size(1,1)));
            }
            Target=X;
        }
        internal void Walk(double dt,int h) {
            MovingLeft=Target<X;
            X+=(float)(Math.Sign(Target-X)*Math.Min(Math.Abs(Target-X),dt*h*(Id==0?.64:.82)));
        }
        static void Heart(Graphics g,float x,float y,float scale,int alpha){
            var tr=g.Save();g.TranslateTransform(x,y);g.ScaleTransform(scale,scale);
            using(var b=new SolidBrush(Color.FromArgb(alpha,248,108,154)))
            using(var edge=new Pen(Color.FromArgb(alpha,255,252,255),1.7f))
            using(var p=new GraphicsPath()){
                p.AddBezier(0,10,-20,-2,-9,-15,0,-6);
                p.AddBezier(0,-6,9,-15,20,-2,0,10);
                g.FillPath(b,p);g.DrawPath(edge,p);
            }
            g.Restore(tr);
        }
        internal static int Breath(double time,int id,int height){
            return (int)Math.Round(.005*height*(1+Math.Sin(time*(1.62+id*.13)+id*2.1)));
        }
        // Moving the same pixels costs less than resampling all 512x512 sprites every tick.
        internal void PaintFrame(Art art,double time,int h,bool focus){
            double t=Math.Max(0,time-Began),phase=time*2.5+Id*1.3;
            double bob=0,tilt=0; string pose="idle";
            bool watching=WatchPose!=null&&Free&&!focus&&OnDuty==JobState.Unknown;
            Point footAt=watching||Act=="journey"?DisplayFeet:Feet;
            if(Held){pose="drag";tilt=3.8*Math.Sin(time*5);bob=.009*Math.Sin(phase);}
            else if(Asleep){pose="sleep";bob=.006*(1+Math.Sin(phase*.65));}
            else if(OnDuty!=JobState.Unknown&&!focus&&Act!="duet"){
                t=Math.Max(0,time-WorkBegan);
                pose=WorkArt.Pose(Id,OnDuty,t);
                if(OnDuty==JobState.Running)bob=.006*Math.Abs(Math.Sin(14*t));
                if(pose=="wave_greet"){tilt=2.5*Math.Sin(t*6);bob=.016*Math.Abs(Math.Sin(t*5));}
            }
            else if(watching){pose=WatchPose;bob=WatchLift;}
            else if(Act=="walk"||Act=="journey"){
                int part=(int)(t*4.6)%2;
                pose=(MovingLeft?"move_left_":"move_right_")+(1+part);
                bob=Id==0?.038+.038*Math.Sin(5*t):.037*Math.Abs(Math.Sin(4.6*Math.PI*t));
                tilt=Id==0?0:Math.Sin(4.6*Math.PI*t)*1.4;
            }else if(Act=="work"){
                // The two dragon frames have the cloud on opposite sides. Give it time to settle.
                pose="work_"+(1+(int)(t*(Id==0?.60:3.8))%2);bob=.006*Math.Abs(Math.Sin(14*t));
            }else if(Act=="rush"){ pose="rush_cheer";bob=.045*Math.Abs(Math.Sin(7*t));tilt=2*Math.Sin(5*t);}
            else if(Act=="eat"){ pose="eat_"+(1+(int)(t*2.2)%2); bob=.012*Math.Abs(Math.Sin(7*t));}
            else if(Act=="pass"){pose=Expression;}
            else if(Act=="greet"){pose="wave_greet";tilt=2*Math.Sin(t*6);}
            else if(Act=="pat"||Act=="goodnight")pose=Expression;
            else if(Act=="chat"||Act=="duet"){
                pose=Expression;
                if(pose=="eat"){pose="eat_"+(1+(int)(t*2.2)%2);bob=.012*Math.Abs(Math.Sin(7*t));}
                if(pose=="wave_greet")tilt=2*Math.Sin(t*6);
            }
            else if(Act=="personal"){
                pose="signature_idle";bob=.007*(1+Math.Sin(phase));
            }
            else if(SleepCue||Act=="homeHint"){
                pose="drowsy";
                if(WaitingCue){
                    if(Id==0&&t>1.2)pose="sit";
                    if(Id==1){tilt=2*Math.Sin(t*3.8);bob=.012*Math.Abs(Math.Sin(t*1.95));}
                    if(Id==2&&t>1.4)pose="sit";
                }
            }
            else if(Act=="sit"){pose="sit";}
            else if(focus)pose="focus_quiet";
            else if(time>=Blink && time<Blink+.17)pose="blink";
            if(pose=="confused")tilt=Id==2?-3:3;
            if(pose=="talk")bob=.008*Math.Abs(Math.Sin(t*6));
            if(pose=="pout_shy")tilt=-2.5;
            if(pose=="laugh_big")bob=.025*Math.Abs(Math.Sin(t*9));
            if(pose=="happy")tilt=3*Math.Sin(t*7)*Math.Max(0,1-t/1.2);
            if(!focus && pose=="idle")bob=.004*(1+Math.Sin(phase));
            double jump=(time-Jump)/.46;
            if(!watching && jump>=0 && jump<1 && !Held && !Asleep && !StarToss.Holding(pose))bob+=.115*4*jump*(1-jump);
            int w=(int)Math.Ceiling(1.42*h); if((w&1)!=0)w++;
            if(board==null||board.Width!=w){
                if(board!=null)board.Dispose();
                board=Art.New(w,(int)Math.Ceiling(1.63*h)+4);lastPose=null;
            }
            int foot=board.Height-(int)Math.Ceiling(.091*h);
            int dy=(int)Math.Round(bob*h);
            int turn=(int)Math.Round(tilt*2);
            int end=footAt.Y-(int)Math.Round(art.Height(Id,pose,h));
            dy=Math.Min(dy,Math.Max(0,end-WorkArea.Top-1));
            // Stretch the seated drawing by a few whole pixels, anchored at
            // the feet. Do not speed up the timer or resample on every tick.
            bool blink=watching&&time>=Blink&&time<Blink+.17&&art.CanWatchBlink(Id,pose);
            int breath=watching?Math.Min(Math.Max(0,end-WorkArea.Top-1-dy),Breath(time,Id,h)):0;
            float inhale=1+breath/(float)h;
            int effect=Asleep&&!focus?100+(int)(time*5)%12:
                ((Act=="pat"||Act=="goodnight")&&pose!="confused"&&time-Love>=0&&time-Love<1.18?(int)((time-Love)*24):-1);
            bool bedsideStar=Id==2&&WaitingCue;
            int code=(turn+20)*200+effect+(bedsideStar?15000:0);
            var pos=new Point(footAt.X-w/2, footAt.Y-foot-dy);
            float density=Math.Min(ScaleFactor,h/111f);
            float chipTop=Math.Max(2,foot-art.Height(Id,pose,h)-31*density-(pose=="confused"?h*.12f:0));
            bool chip=OnDuty!=JobState.Unknown&&!focus&&pos.Y+chipTop>=WorkArea.Top+1;
            if(chip)code+=40000*(int)OnDuty;
            Pose=pose;
            PointF anchor=art.BubbleAnchor(Id,pose,h);
            Bubble=new Point(footAt.X+(int)Math.Round(anchor.X),footAt.Y+(int)Math.Round(anchor.Y*inhale)-dy);
            if(chip)Bubble=new Point(footAt.X,Math.Min(Bubble.Y,pos.Y+(int)chipTop-2));
            string cloud=watching&&art.CanShowCloud(Id,pose)?WatchCloud:null;
            int shake=cloud==null?0:WatchShake;
            if(code!=lastId||pose!=lastPose||cloud!=drawnCloud||drawnShake!=shake||drawnBlink!=blink||drawnBreath!=breath){
                pivotY=(int)Math.Round(foot-.45f*h);
                hitAngle=(float)(turn*.5*Math.PI/180);
                hitBounds=art.HitBounds(Id,pose,h);
                hitBounds.Y*=inhale;hitBounds.Height*=inhale;
                hitBounds.Offset(0,foot);
                using(var g=Art.PenBoard(board)){
                    g.Clear(Color.Transparent);
                    var save=g.Save();g.TranslateTransform(w*.5f,foot-.45f*h);g.RotateTransform(turn*.5f);
                    if(breath>0){
                        g.TranslateTransform(0,.45f*h);
                        g.ScaleTransform(1,inhale);
                        g.TranslateTransform(0,-.45f*h);
                    }
                    art.Draw(g,Id,pose,0,.45f*h,h);
                    if(blink)art.DrawWatchBlink(g,Id,0,.45f*h,h);
                    art.PassCloud(g,Id,pose,0,.45f*h,h);
                    if(cloud!=null)art.Prop(g,cloud,(.39f+shake*.009f)*h,-.47f*h,.23f*h);
                    g.Restore(save);
                    if(pose=="confused")
                        art.Prop(g,"prop_question",w*.5f-.39f*h,foot-1.04f*h,.235f*h);
                    if(chip){
                        var mark=g.Save();
                        g.TranslateTransform(w*.5f,chipTop);
                        LedgerPaint.Prepare(g,density);
                        LedgerPaint.Fill(g,Color.FromArgb(240,Color.White),-40,-1.3f,80,25.6f,25);
                        WorkArt.Chip(g,Id,OnDuty,-38.5f,0,77,true,false);
                        g.Restore(mark);
                    }
                    if(bedsideStar)
                        art.Prop(g,"prop_star_gold",w*.5f-.36f*h,foot-.12f*h,.18f*h);
                    if(effect>=100) {
                        for(int k=0;k<2;k++){
                            float f=((effect-100+k*6)%12)/12f;
                            var rect=new RectangleF(w*.5f+h*(.13f+f*.14f),foot-art.Height(Id,pose,h)-h*f*.22f,h*.20f,h*.18f);
                            using(var path=Art.Round(rect,.16f*h))g.FillPath(Brushes.WhiteSmoke,path);
                            Art.Word(g,"z",h*(.105f+f*.035f),Art.Accent[Id],rect,true);
                        }
                    }else if(effect>=0){
                        for(int k=0;k<3;k++){
                            float f=(effect-k*3)/22f;
                            if(f<0||f>1)continue;
                            float side=k==1?-.26f:k==2?.08f:.24f;
                            Heart(g,w*.5f+h*(side*(1+f*.5f)),foot-h*(.91f+.31f*f),h*(k==0?.0078f:.0053f),
                                  (int)(255*Math.Min(1,2-2*f)));
                        }
                    }
                }
                lastId=code;lastPose=pose;drawnCloud=cloud;drawnShake=shake;drawnBlink=blink;drawnBreath=breath;
            }else if(pos==lastPos&&Visible)return;
            Present(board,pos.X,pos.Y);lastPos=pos;if(!Visible)Show();
        }
        internal void DrawPreview(Graphics g, Point origin){var at=PointToScreen(Point.Empty);g.DrawImageUnscaled(board,at.X-origin.X,at.Y-origin.Y);}
        protected override void Dispose(bool disposing){if(disposing&&board!=null){board.Dispose();board=null;}base.Dispose(disposing);}
    }
    internal sealed class Star:Layer {
        Bitmap board;
        internal Star(){Ghost=true;Text="同居屋的小道具";}
        internal Size SurfaceSize {get{return board.Size;}}
        internal void DrawPreview(Graphics g,Point origin){var at=PointToScreen(Point.Empty);g.DrawImageUnscaled(board,at.X-origin.X,at.Y-origin.Y);}
        internal void At(Art art,float x,float y,int size,double progress,string prop="prop_star_gold"){
            int w=(int)(size*1.57)+4;
            if(board==null||board.Width!=w){if(board!=null)board.Dispose();board=Art.New(w,w);}
            using(var g=Art.PenBoard(board)){
                g.Clear(Color.Transparent);g.TranslateTransform(w/2f,w/2f);g.RotateTransform((float)(progress*168));
                art.Prop(g,prop,0,0,size);
            }
            Present(board,(int)Math.Round(x-w*.5f),(int)Math.Round(y-w*.5f));if(!Visible)Show();
        }
        protected override void Dispose(bool disposing){if(disposing&&board!=null){board.Dispose();board=null;}base.Dispose(disposing);}
    }
}
