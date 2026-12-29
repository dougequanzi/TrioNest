using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Nest {
    // The board owns the pixels of a view, never a second simulation.
    internal sealed partial class HomeBoard : PaperForm {
        internal Func<bool> CancelPointer;
        readonly Art art;
        readonly Action<string,int> command;
        readonly Bitmap badge;
        Bitmap page,scene;
        WeakReference lastSource;
        readonly string[] mood=new string[3],pose=new string[3],latest=new string[3];
        readonly bool[] inside=new bool[3],hidden=new bool[3];
        readonly int[,] levels=new int[3,4];
        readonly List<Note> notes=new List<Note>();
        DateTime minute;
        bool sidebar=true,details,ready,dirty=true,roomDirty=true;
        int selected;
        string hover,pressed,focus;
        readonly List<Hit> hits=new List<Hit>();

        internal int SelectedPet {get{return selected;}}
        internal bool DetailsOpen {get{return details;}}
        internal Rectangle RoomBounds {get{return new BoardLayout(ClientSize,sidebar).Room;}}
        sealed class BoardLayout {
            internal readonly float Scale,W,H,Bar,Left,Right,Panel,PanelW,BodyY,BodyH;
            internal readonly Rectangle Room;
            internal readonly bool Narrow;
            internal BoardLayout(Size size,bool side){
                float w=Math.Max(1,size.Width),h=Math.Max(1,size.Height);
                Scale=Math.Min(Math.Min(w/930,h/600),Math.Max(.78f,Math.Min(w/1280,h/800)));
                W=w/Scale;H=h/Scale;Narrow=W<1150;
                float edge=Math.Max(Narrow?20:36,(W-1620)*.5f);
                Left=edge;Right=W-edge;Bar=Narrow?70:82;
                PanelW=Narrow?284:322;
                Panel=Right-PanelW;
                var sideWidth=side?PanelW+(Narrow?12:22):0;
                float cx=(Left+Right-sideWidth)*.5f,cy=(H+Bar-58)*.5f;
                float z=Math.Min((Right-Left-sideWidth+8)/560,(H-Bar-102)/380);
                int width=Math.Max(1,(int)Math.Round(560*z*Scale)),height=Math.Max(1,(int)Math.Round(380*z*Scale));
                Room=new Rectangle((int)Math.Round(cx*Scale-width*.5f),(int)Math.Round(cy*Scale-height*.5f),width,height);
                BodyH=Math.Min(568,H-Bar-110);BodyY=cy-BodyH*.5f;
            }
        }
        sealed class Hit {
            internal string Action,Key;
            internal int Id;
            internal RectangleF Box;
        }
        sealed class Note {
            internal DateTime Time;
            internal string Text;
            internal int Id;
        }
        internal HomeBoard(Art art,Action<string,int> command){
            this.art=art;this.command=command;
            Text="三小只同居屋";BackColor=Paper;
            StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;
            SetStyle(ControlStyles.ResizeRedraw|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint,true);
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("house/house.png"))
            using(var source=new Bitmap(stream)){
                badge=Art.New(112,112);
                using(var g=Art.PenBoard(badge))g.DrawImage(source,new Rectangle(0,0,112,112));
            }
            var screen=Screen.FromPoint(Cursor.Position);
            var a=screen.WorkingArea;
            float z=Math.Min(DisplayDpi.At(screen),Math.Min((a.Width-32f)/1280,(a.Height-82f)/800));
            MinimumSize=new Size(Math.Min(a.Width,748),Math.Min(a.Height,524));
            ClientSize=new Size((int)(1280*z),(int)(800*z));
            Location=new Point(a.Left+(a.Width-Width)/2,a.Top+(a.Height-Height)/2);
            ready=true;
        }
        [StructLayout(LayoutKind.Sequential)] struct Suggested {public int X,Y,Right,Bottom;}
        protected override void WndProc(ref Message m){
            if(m.Msg==0x02e0&&ready&&m.LParam!=IntPtr.Zero){
                var b=(Suggested)Marshal.PtrToStructure(m.LParam,typeof(Suggested));
                var a=Screen.FromRectangle(Rectangle.FromLTRB(b.X,b.Y,b.Right,b.Bottom)).WorkingArea;
                MinimumSize=new Size(Math.Min(a.Width,748),Math.Min(a.Height,524));
                int w=Math.Min(a.Width,b.Right-b.X),h=Math.Min(a.Height,b.Bottom-b.Y);
                Bounds=new Rectangle(Math.Max(a.Left,Math.Min(b.X,a.Right-w)),Math.Max(a.Top,Math.Min(b.Y,a.Bottom-h)),w,h);
                m.Result=IntPtr.Zero;return;
            }
            base.WndProc(ref m);
        }

        // Copy only new frames. The caller can dispose or reuse its bitmap immediately.
        internal void UpdateScene(Bitmap room,Profile profile,string[] moods,string[] poses,DateTime local,bool force=false){
            if(IsDisposed)return;
            bool rebind=force||lastSource==null||!ReferenceEquals(lastSource.Target,room);
            var time=new DateTime(local.Year,local.Month,local.Day,local.Hour,local.Minute,0);
            bool changes=minute!=time,history=minute.Date!=time.Date;
            minute=time;
            for(int i=0;i<3;i++){
                var p=profile.Pets[i];
                string next=poses==null||poses[i]==null?"idle":poses[i];
                bool hide=p.Hidden||profile.Hidden;
                changes|=inside[i]!=p.Inside||hidden[i]!=hide||mood[i]!=moods[i]||pose[i]!=next;
                history|=latest[i]!=p.Recent;
                inside[i]=p.Inside;hidden[i]=hide;mood[i]=moods[i];pose[i]=next;latest[i]=p.Recent;
                var life=p.Life;
                for(int j=0;j<4;j++){
                    int n=(int)Math.Round(j==0?life.Energy:j==1?life.Food:j==2?life.Fun:life.Company);
                    if(levels[i,j]!=n&&details&&selected==i)changes=true;
                    levels[i,j]=n;
                }
            }
            if(history)ReadNotes(profile);
            if(rebind){
                if(room==null||scene==null||scene.Size!=room.Size){
                    if(scene!=null)scene.Dispose();
                    scene=room==null?null:Art.New(room.Width,room.Height);
                }
                if(room!=null)using(var g=Graphics.FromImage(scene)){
                    g.CompositingMode=CompositingMode.SourceCopy;
                    g.DrawImageUnscaled(room,0,0);
                }
                if(lastSource==null)lastSource=new WeakReference(room);else lastSource.Target=room;
                roomDirty=true;
            }
            if(changes||history)RefreshBoard();
            else if(rebind)Invalidate(RoomBounds);
        }
        void ReadNotes(Profile data){
            notes.Clear();
            for(int i=0;i<3;i++){
                foreach(string item in data.Pets[i].Entries()){
                    var date=DateTime.MinValue;
                    string text=item;
                    if(item.Length>11){
                        for(int year=minute.Year;year>=Math.Max(1,minute.Year-4);year--){
                            DateTime parsed;
                            if(DateTime.TryParseExact(year.ToString("0000",CultureInfo.InvariantCulture)+"/"+item.Substring(0,11),
                                "yyyy/MM/dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out parsed)&&parsed<=minute){
                                date=parsed;text=item.Substring(11).TrimStart();break;
                            }
                        }
                    }
                    notes.Add(new Note{Id=i,Time=date,Text=text});
                }
            }
            notes.Sort((a,b)=>b.Time.CompareTo(a.Time));
        }
        internal void SelectPet(int id){
            if(id>=0&&id<3){selected=id;if(!sidebar)roomDirty=true;sidebar=details=true;}
            else details=false;
            focus=hover=pressed=null;RefreshBoard();
        }
        void RefreshBoard(){dirty=true;Invalidate();}
        void ReleasePage(){
            if(page!=null)page.Dispose();page=null;
            dirty=roomDirty=true;
        }
        void ReleaseScene(){
            if(scene!=null)scene.Dispose();
            scene=null;lastSource=null;ReleasePage();
        }
        protected override void OnResize(EventArgs e){
            if(WindowState==FormWindowState.Minimized)ReleaseScene();else ReleasePage();
            hover=pressed=null;
            base.OnResize(e);
        }
        protected override void OnVisibleChanged(EventArgs e){
            if(!Visible){ReleaseScene();hover=focus=pressed=null;}
            base.OnVisibleChanged(e);
        }
        protected override void Dispose(bool disposing){
            if(disposing){
                ReleasePage();
                if(scene!=null)scene.Dispose();scene=null;
                if(badge!=null)badge.Dispose();
            }
            base.Dispose(disposing);
        }
        protected override void OnPaintBackground(PaintEventArgs e){}
        protected override void OnPaint(PaintEventArgs e){
            Render();
            if(page!=null)e.Graphics.DrawImageUnscaled(page,0,0);
            base.OnPaint(e);
        }
        internal Bitmap Snapshot(){Render();return page==null?null:(Bitmap)page.Clone();}
        void Render(){
            if(!ready||IsDisposed||ClientSize.Width<1||ClientSize.Height<1||(!dirty&&!roomDirty))return;
            if(page==null)page=Art.New(ClientSize.Width,ClientSize.Height);
            var l=new BoardLayout(ClientSize,sidebar);
            using(var g=Art.PenBoard(page)){
                if(!dirty)g.SetClip(l.Room);
                else if(!roomDirty)g.ExcludeClip(l.Room);
                PaintHouse(g,l);
                if(dirty){
                    hits.Clear();g.ScaleTransform(l.Scale,l.Scale);
                    Header(g,l);
                    if(sidebar){if(details)Details(g,l);else Residents(g,l);}
                    Footer(g,l);
                    var cursor=hits.Find(b=>b.Key==focus);
                    if(cursor!=null)using(var pen=new Pen(Violet,2){DashStyle=DashStyle.Dot})g.DrawRectangle(pen,Rectangle.Round(cursor.Box));
                }
            }
            dirty=roomDirty=false;
        }
        Hit At(Point point){
            Render();
            var z=new BoardLayout(ClientSize,sidebar).Scale;
            return hits.Find(h=>h.Box.Contains(point.X/z,point.Y/z));
        }
        void ActivateHit(Hit hit){
            if(hit.Action=="sidebar"){
                sidebar=!sidebar;roomDirty=true;focus=pressed=hover=null;RefreshBoard();return;
            }
            if(hit.Action=="living"){roomDirty|=!sidebar;sidebar=true;SelectPet(-1);return;}
            if(hit.Action=="select"||hit.Action=="switch"){SelectPet(hit.Id);return;}
            if(hit.Action=="note"){command("journal",hit.Id);return;}
            command(hit.Action,hit.Id);
        }
        protected override void OnMouseMove(MouseEventArgs e){
            base.OnMouseMove(e);
            if(IsDisposed||e.Button!=MouseButtons.None)return;
            Hit hit=At(e.Location);
            string next=hit==null?null:hit.Key;
            if(hover!=next){hover=next;Cursor=hit==null?Cursors.Default:Cursors.Hand;RefreshBoard();}
        }
        protected override void OnMouseLeave(EventArgs e){
            if(hover!=null){hover=null;Cursor=Cursors.Default;RefreshBoard();}
            base.OnMouseLeave(e);
        }
        protected override void OnMouseDown(MouseEventArgs e){
            if(e.Button==MouseButtons.Left){
                var hit=At(e.Location);
                pressed=hit==null?null:hit.Key;
                if(focus!=null){focus=null;RefreshBoard();}
            }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e){
            string key=pressed;pressed=null;
            base.OnMouseUp(e);
            if(IsDisposed||e.Button!=MouseButtons.Left||key==null)return;
            Hit hit=At(e.Location);
            if(hit!=null&&hit.Key==key)ActivateHit(hit);
        }
        protected override void OnMouseCaptureChanged(EventArgs e){
            if(!Capture)pressed=null;
            base.OnMouseCaptureChanged(e);
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys key){
            if(key==Keys.Escape){
                if(CancelPointer!=null&&CancelPointer())return true;
                if(Capture){Capture=false;return true;}
                if(details)SelectPet(-1);else command("close",selected);
                return true;
            }
            if(key==Keys.Tab||key==(Keys.Shift|Keys.Tab)||key==Keys.Enter||key==Keys.Space){
                Render();
                if(hits.Count==0)return true;
                int i=hits.FindIndex(h=>h.Key==focus);
                if(key==Keys.Enter||key==Keys.Space){if(i>=0)ActivateHit(hits[i]);return true;}
                bool reverse=(key&Keys.Shift)!=0;
                focus=hits[i<0?(reverse?hits.Count-1:0):(i+(reverse?-1:1)+hits.Count)%hits.Count].Key;
                RefreshBoard();return true;
            }
            if(key==Keys.Left||key==Keys.Right){
                SelectPet((selected+(key==Keys.Right?1:2))%3);return true;
            }
            return base.ProcessCmdKey(ref msg,key);
        }
    }
}
