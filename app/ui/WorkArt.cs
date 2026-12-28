using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace Nest {
    internal static class WorkArt {
        // Two lines per character and state. Only this local script supplies dialogue.
        static readonly string[][] lines={
            new[]{"小蓝云，盯住回车键。","这段交给本龙。","先等等，这一步得你点头。","替本龙看一眼确认框？",
                  "写好啦，夸我也可以。","小蓝云，收工！","好，本龙把爪子收回来。","这一趟先停在这儿。",
                  "咦？这一步报错了。","小蓝云别慌，一起查错。"},
            new[]{"我在忙，饭也给你温着。","我来把这一步理清楚。","这一步想请你确认一下。","先放下勺子，等你点头。",
                  "好啦，这份也做好了。","做完啦，要来碗饭吗？","我先停下，陪你歇歇。","好，这份先放一边。",
                  "这里出错了，一起看看？","这一步没做好，等你来看看。"},
            new[]{"爪子借我，正在忙喵。","星星排好队，开工喵。","先别挠耳朵，帮我确认喵。","这里等你点头喵。",
                  "做完一件，点亮一颗星！","收工喵，星星给你。","收到，收爪喵。","这一趟先不追啦。",
                  "喵？这一步出错了。","星星打了个结，来查错喵。"}
        };
        static readonly string[] labels={"未知","工作中","待确认","已完成","已中断","出错了"};
        internal static string Label(JobState state){return labels[(int)state];}
        internal static string Line(int id,WorkSignal s){
            if(s==null)return "工作状态联动已关闭";
            if(s.State==JobState.Unknown)return s.Via;
            int choice=0;
            foreach(char c in s.Key)choice=(choice*31+c)&255;
            return lines[id][((int)s.State-1)*2+(choice&1)];
        }
        internal static string Stamp(WorkSignal s,DateTime utc){
            if(s==null||s.Utc==default(DateTime))return "";
            var date=s.Utc.ToLocalTime();
            return date.ToString(date.Date==utc.ToLocalTime().Date?"HH:mm:ss":"MM/dd HH:mm",CultureInfo.InvariantCulture);
        }
        internal static Color Tone(JobState state,int id){
            switch(state){
                case JobState.Running:return Art.Accent[id];
                case JobState.Waiting:return Color.FromArgb(166,91,12);
                case JobState.Done:return LedgerPaint.Good;
                case JobState.Failed:return Color.FromArgb(184,58,83);
                default:return LedgerPaint.Muted;
            }
        }
        internal static string Pose(int id,JobState state,double age){
            switch(state){
                case JobState.Running:return "work_"+(1+(int)(age*(id==0?.60:3.8))%2);
                case JobState.Waiting:return age%12<1.7?"wave_greet":age%12<3?"pout_shy":"sit";
                case JobState.Done:return age<1.75?"wave_greet":id==2?"laugh_big":"happy";
                case JobState.Cancelled:return age<2.5?"pout_shy":"sit";
                case JobState.Failed:return "confused";
                default:return "idle";
            }
        }
        internal static void Chip(Graphics g,int id,JobState state,float x,float y,float width,bool solid,bool disabled){
            Color tone=Tone(state,id),ink=solid?Color.White:tone;
            LedgerPaint.Fill(g,solid?tone:LedgerPaint.Tint(tone,.105),x,y,width,23,23);
            using(var pen=new Pen(ink,1.65f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}){
                float cx=x+14,cy=y+11.5f;
                switch(state){
                    case JobState.Running:
                        for(int j=-1;j<=1;j++)g.DrawLine(pen,cx+4*j,cy+4,cx+4*j,cy-(j==0?5:j<0?0:2));
                        break;
                    case JobState.Waiting:
                        g.DrawEllipse(pen,cx-5,cy-5,10,10);
                        g.DrawLines(pen,new[]{new PointF(cx,cy-3),new PointF(cx,cy),new PointF(cx+2,cy+1)});
                        break;
                    case JobState.Done:
                        g.DrawLines(pen,new[]{new PointF(cx-4,cy),new PointF(cx-1,cy+3),new PointF(cx+5,cy-3)});
                        break;
                    case JobState.Cancelled:g.DrawRectangle(pen,cx-3.5f,cy-3.5f,7,7);break;
                    case JobState.Failed:
                        g.DrawLine(pen,cx,cy-4,cx,cy+1);g.DrawLine(pen,cx,cy+4,cx+.1f,cy+4);break;
                    default:g.DrawLine(pen,cx-3,cy,cx+3,cy);break;
                }
            }
            LedgerPaint.Mid(g,disabled?"已关闭":Label(state),12.4f,ink,x+21,y,width-26,23,true);
        }
        internal static void Detail(Graphics g,int id,WorkSignal s,DateTime utc,float x,float y,float width){
            var state=s==null?JobState.Unknown:s.State;
            Color c=Tone(state,id);
            LedgerPaint.Fill(g,LedgerPaint.Tint(c,.064),x,y,width,59,17);
            LedgerPaint.Label(g,Line(id,s),13.2f,LedgerPaint.Ink,x+10,y+5,width-20,25,true);
            string source=s==null?"可在右上角开启":s.State==JobState.Unknown?"等待明确的工作事件":
                (s.Terminal?"上次 · ":"")+s.Via;
            LedgerPaint.Label(g,source,11.5f,LedgerPaint.Muted,x+10,y+29,width-97,24);
            LedgerPaint.Right(g,Stamp(s,utc),11.5f,LedgerPaint.Muted,x+width-99,y+29,89,24);
        }
    }
}
