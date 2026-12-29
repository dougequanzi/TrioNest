using System;
using System.Drawing;
using System.Linq;
using Map = System.Collections.Generic.Dictionary<string,object>;

namespace Nest {
    // The fractions span the available travel, so a house on an edge stays on
    // that edge after a DPI change. Resolving on a fallback screen never re-pins it.
    public sealed class HousePosition {
        string device="";
        double? x,y;
        public string Device {
            get{return device;}
            set{device=String.IsNullOrWhiteSpace(value)||value.Length>128||value.Any(char.IsControl)?"":value;}
        }
        public double? X {get{return x;}set{x=Fraction(value);}}
        public double? Y {get{return y;}set{y=Fraction(value);}}
        static double? Fraction(double? value){
            if(!value.HasValue||Double.IsNaN(value.Value)||Double.IsInfinity(value.Value))return null;
            return Math.Max(0,Math.Min(1,value.Value));
        }
        static double? Number(Map data,string key){
            object value;
            if(!data.TryGetValue(key,out value))return null;
            if(value is int||value is long||value is double||value is decimal)return Convert.ToDouble(value);
            return null;
        }
        internal static HousePosition FromJson(Map data){
            if(data==null)return new HousePosition();
            object name;
            data.TryGetValue("Device",out name);
            return new HousePosition{Device=name as string,X=Number(data,"X"),Y=Number(data,"Y")};
        }

        internal Rectangle Resolve(Rectangle work,int edge){
            if(work.Width<=0||work.Height<=0)return Rectangle.Empty;
            edge=Math.Max(1,Math.Min(edge,Math.Min(work.Width,work.Height)));
            int dx=work.Width-edge,dy=work.Height-edge;
            int margin=Math.Max(1,edge/4);
            int left=dx-Math.Min(margin,dx/2),top=Math.Min(margin,dy/2);
            if(X.HasValue&&Y.HasValue){
                left=(int)Math.Round(dx*X.Value);
                top=(int)Math.Round(dy*Y.Value);
            }
            return new Rectangle(work.Left+left,work.Top+top,edge,edge);
        }
        internal void Pin(string device,Rectangle work,Rectangle bounds){
            if(work.Width<=0||work.Height<=0||bounds.Width<=0||bounds.Height<=0)return;
            int dx=work.Width-bounds.Width,dy=work.Height-bounds.Height;
            Device=device;
            X=dx>0?((double)bounds.Left-work.Left)/dx:1;
            Y=dy>0?((double)bounds.Top-work.Top)/dy:0;
        }
    }
}
