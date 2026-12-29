using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class ParlorArt {
        // Paint on the shell in room coordinates, behind occupants and the pendant.
        // The original sunset is retained at dusk. Glazing excludes the wooden bars.
        static readonly PointF[] opening={
            new PointF(175,177),new PointF(194,150),new PointF(211,144),new PointF(236,144),
            new PointF(256,149),new PointF(277,181),new PointF(277,220),new PointF(175,220)
        };
        void WindowLight(Graphics g){
            if(Picture==null||Picture.Sky==0)return;
            bool night=Picture.Sky>=2;
            var scene=g.Save();
            g.ScaleTransform(k,k);
            var pane=g.Save();
            using(var path=new GraphicsPath()){
                path.AddPolygon(opening);
                g.SetClip(path,CombineMode.Intersect);
            }
            foreach(int x in new[]{195,223,254})g.ExcludeClip(new Rectangle(x,141,4,82));
            foreach(int y in new[]{164,192})g.ExcludeClip(new Rectangle(172,y,109,4));
            using(var sky=new LinearGradientBrush(new Rectangle(170,140,110,84),
                night?Color.FromArgb(234,40,44,106):Color.FromArgb(177,106,198,255),
                night?Color.FromArgb(173,102,110,201):Color.FromArgb(72,255,249,202),90f)){
                g.FillRectangle(sky,170,141,110,82);
            }
            using(var gold=new SolidBrush(Color.FromArgb(240,255,243,181))){
                g.FillEllipse(gold,232,149,12,12);
                if(night){
                    using(var shadow=new SolidBrush(Color.FromArgb(54,58,123)))g.FillEllipse(shadow,236,147,11,11);
                    foreach(Point star in new[]{new Point(186,177),new Point(203,161),new Point(217,174),
                        new Point(267,185),new Point(242,188),new Point(205,199),new Point(215,152),new Point(235,171)})
                        g.FillEllipse(gold,star.X,star.Y,1.6f,1.6f);
                }
            }
            g.Restore(pane);
            if(night){
                bool lit=Picture.Sky==3;
                using(var glow=new GraphicsPath()){
                    glow.AddEllipse(251,113,128,118);
                    using(var brush=new PathGradientBrush(glow)){
                        brush.CenterColor=Color.FromArgb(lit?138:34,255,225,124);
                        brush.SurroundColors=new[]{Color.Transparent};
                        g.FillPath(brush,glow);
                    }
                }
            }
            g.Restore(scene);
        }
        internal bool OnFurniture(PointF pos){return InFront(pos,desk,Spec.Desk)||InFront(pos,table,Spec.Table);}
    }
    internal sealed partial class Room {
        void IndoorItems(ToolStripItemCollection list,int preferred,string filter){
            if(Visiting){
                Item(list,VisitLabel,null,false,false);
                Item(list,"结束这次互动",()=>{CancelVisit();DrawHouse();});
                return;
            }
            int start=list.Count;
            foreach(var a in pets.OrderBy(p=>p.Id==preferred?0:1)){
                if(!RoomAvailable(a))continue;
                foreach(var b in pets){
                    if(a==b||!RoomAvailable(b))continue;
                    var options=new[]{"meal","care","star"}.Where(k=>(filter==""||filter==k)&&CanVisit(k,a.Id,b.Id)).ToArray();
                    if(options.Length==0)continue;
                    var names=Art.Names[a.Id]+" → "+Art.Names[b.Id];
                    var items=filter==""?Item(list,names,null).DropDownItems:list;
                    foreach(var kind in options){
                        string title=kind=="meal"?"送一碗饭":kind=="care"?"陪她坐一会儿":"传星星";
                        Item(items,(filter==""?"":names+"    ")+title,()=>{
                            if(InviteInside(kind,a.Id,b.Id))DrawHouse();
                        });
                    }
                }
            }
            if(start==list.Count)Item(list,Focused?"专注时暂停互动":state.Ghost?"先关闭鼠标穿透":
                pets.Count(RoomAvailable)<2?"先叫两位室友回家":"室友正忙，等一会儿吧",null,false,false);
        }
        void PopupIndoorMenu(){
            if(!testing&&boardMenu.Items.Count>0)boardMenu.Show(Cursor.Position);
        }
        void FurniturePress(PointF pt){
            if(!RoomOnScreen)return;
            bool desk=new RectangleF(51,238,87,99).Contains(pt);
            bool tea=new RectangleF(155,262,88,84).Contains(pt);
            bool sofa=new RectangleF(395,221,145,114).Contains(pt);
            bool rug=new RectangleF(94,292,289,57).Contains(pt);
            if(!desk&&!tea&&!sofa&&!rug)return;
            ResetBoardMenu();var list=boardMenu.Items;
            if(desk){
                Item(list,"书桌    打开工作手账",OpenBook);
                IndoorItems(list,current,"care");
            }else if(tea||sofa){
                foreach(var p in pets.Where(RoomAvailable)){
                    string act=tea?"eat":p.Asleep?"greet":"sleep";
                    Item(list,(tea?"请她吃饭":p.Asleep?"叫醒她":"在家休息")+"    "+Art.Names[p.Id],
                        ()=>{if(RoomAvailable(p)&&!InVisit(p)&&OffDuty(p))Solo(p.Id,act);},
                        false,!InVisit(p)&&OffDuty(p)&&(p.Free||!tea&&p.Asleep));
                }
                if(tea)IndoorItems(list,current,"meal");
                if(list.Count==0)Item(list,"沙发还空着，等室友回家",null,false,false);
            }else IndoorItems(list,current,"star");
            PopupIndoorMenu();
        }
    }
}
