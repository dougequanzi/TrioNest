using System;
using System.Drawing;

namespace Nest {
    // Hold briefly on both sides of a turn. The next throw starts from the same hand.
    internal struct StarToss {
        internal readonly bool Sending,Receiving;
        internal readonly float X,Y;
        internal readonly double Spin;
        internal StarToss(int leg,double phase,PointF from,PointF to,float lift,float ceiling,float sway=0){
            Sending=phase<.17;Receiving=phase>=.83;
            float f=(float)Math.Max(0,Math.Min(1,(phase-.12)/.76));
            float arc=4*f*(1-f);
            // Limit just the arc. A ceiling must never move either catch point.
            lift=Math.Min(lift,Math.Max(0,Math.Min(from.Y,to.Y)-ceiling));
            X=from.X+(to.X-from.X)*f+sway*arc;
            Y=from.Y+(to.Y-from.Y)*f-lift*arc;
            Spin=(leg+f)*360.0/168;
        }
        internal static bool Right(float x,float partner,int id,int other){
            // Even at close range the receiver turns toward the other pet. Break
            // ties consistently for a pair on the same vertical line.
            return partner>x || (partner==x && id<other);
        }
        internal static string Pose(bool right){return right?"pass_right":"pass_left";}
        internal static bool Holding(string pose){return pose=="pass_right"||pose=="pass_left";}
        internal static int Size(int height,double timeLeft){
            // The centre must follow the lower tip as the final star shrinks.
            return (int)(height*.23*Math.Max(0,Math.Min(1,timeLeft/.45)));
        }
    }
}
