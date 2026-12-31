using System;

namespace Nest {
    internal enum WatchKind { Warmup, Still, Color, Motion, Cut, Rhythm, Invalid }

    // No pixels, window identity or text cross the boundary into the emotion model.
    internal sealed class WatchCue {
        internal WatchKind Kind;
        internal int Strength, Direction;
        internal double Brightness, Suddenness, Warmth, Saturation, Motion, Rhythm, Duration;
        internal bool Fresh,HasSample,HasSpot;
        internal double SpotX,SpotY;
        internal double Hz;
    }

    // One instance per invitation. The caller owns the current, tightly packed BGRA
    // sample. Only its immediately preceding sample is retained by this detector.
    internal sealed class WatchFeatures {
        const double WarmupSeconds=2, MergeSeconds=1.25;
        int width,height,direction,stableTone,candidateTone;
        byte[] previous;
        WatchKind kind;
        double started,lastTime,since,lastCut,cutRate,moving,lastMovement,toneSince;
        double lastLight,lastWarmth,lastSaturation,noiseFloor;
        bool following;
        readonly WatchSpot spot=new WatchSpot();

        internal void Clear(){
            if(previous!=null)Array.Clear(previous,0,previous.Length);
            previous=null;spot.Reset();
            width=height=direction=stableTone=candidateTone=0;
            started=lastTime=since=lastLight=lastWarmth=lastSaturation=noiseFloor=cutRate=toneSince=0;
            lastCut=moving=lastMovement=double.NegativeInfinity;
            kind=WatchKind.Warmup;following=false;
        }
        WatchCue Invalid(){
            Clear();
            return new WatchCue{Kind=WatchKind.Invalid};
        }
        static double Unit(double n){return Math.Max(0,Math.Min(1,n));}
        static int Score(double n){return (int)Math.Round(Math.Min(80,Math.Max(0,n)));}
        static int Difference(byte[] a,int x,byte[] b,int y){
            return Math.Max(Math.Abs(a[x]-b[y]),Math.Max(Math.Abs(a[x+1]-b[y+1]),Math.Abs(a[x+2]-b[y+2])));
        }

        // Find horizontal displacement by comparing a sparse grid with the
        // previous sample. Require a clear advantage over zero AND the other
        // direction. A flash or a periodic pattern alone has no reliable sign.
        int Shift(byte[] current){
            int limit=Math.Min(14,width/6);
            if(limit==0)return 0;
            int left=int.MaxValue,right=int.MaxValue,still=0;
            for(int delta=-limit;delta<=limit;delta++){
                int cost=0;
                for(int y=0;y<height;y+=2){
                    int start=(y*width+limit)*4,end=((y+1)*width-limit)*4;
                    for(int k=start;k<end;k+=8)
                        cost+=Difference(current,k,previous,k-4*delta);
                }
                if(delta<0)left=Math.Min(left,cost);
                else if(delta>0)right=Math.Min(right,cost);
                else still=cost;
            }
            if(Math.Min(left,right)>=.72*still)return 0;
            if(left<.83*right)return -1;
            if(right<.83*left)return 1;
            return 0;
        }

        WatchCue Stamp(WatchCue cue,double seconds){
            if(cue.Kind!=kind){kind=cue.Kind;since=seconds;}
            cue.HasSample=true;
            cue.Duration=seconds-since;
            lastTime=seconds;
            lastLight=cue.Brightness;lastWarmth=cue.Warmth;lastSaturation=cue.Saturation;
            return cue;
        }

        // WGC can withhold frames when a window is entirely still. The caller
        // invokes this only on a live, verified source. A heartbeat advances time
        // without manufacturing another event or delaying the next real sample.
        internal WatchCue Unchanged(double seconds){
            if(previous==null||double.IsNaN(seconds)||double.IsInfinity(seconds)||
                seconds<lastTime||seconds-lastTime>1.5){
                Clear();
                return new WatchCue{Kind=WatchKind.Warmup};
            }
            direction=0;spot.Reset();
            noiseFloor*=.85;
            if(seconds-lastMovement>.55)following=false;
            if(seconds-toneSince>=1)stableTone=candidateTone;
            return Stamp(new WatchCue{
                Kind=seconds-started<WarmupSeconds?WatchKind.Warmup:WatchKind.Still,
                Brightness=lastLight,Warmth=lastWarmth,Saturation=lastSaturation
            },seconds);
        }

        internal WatchCue Push(byte[] bgra,int w,int h,double seconds){
            if(bgra==null||w<1||w>160||h<1||h>160||bgra.Length!=w*h*4||
               double.IsNaN(seconds)||double.IsInfinity(seconds)||seconds<0)return Invalid();
            if(previous!=null&&(w!=width||h!=height||seconds<lastTime||seconds-lastTime>1.5))Clear();
            bool first=previous==null;
            if(first){
                Clear();width=w;height=h;started=since=toneSince=seconds;
                previous=new byte[bgra.Length];
            }

            int n=w*h,visible=0,lit=0,changed=0,large=0,red=0,green=0,blue=0,total=0;
            int margin=w/8,top=w*(h/5)*4,bottom=bgra.Length-top;
            bool centerLit=false;spot.Begin();
            double light=0,balance=0,saturation=0,motion=0;
            for(int i=0;i<bgra.Length;i+=4){
                if(bgra[i+3]==0)continue;
                int b=bgra[i],g=bgra[i+1],r=bgra[i+2];
                int hi=Math.Max(r,Math.Max(g,b)),lo=Math.Min(r,Math.Min(g,b));
                visible++;
                if(hi>4){
                    lit++;
                    if(!centerLit&&i>=top&&i<bottom){
                        int col=(i/4)%w;
                        centerLit=col>=margin&&col<w-margin;
                    }
                    saturation+=(double)(hi-lo)/hi;
                }
                light+=(54*r+183*g+19*b)/256.0;
                balance+=r-b;
                if(first||previous[i+3]==0)continue;
                int d=Difference(bgra,i,previous,i);
                if(d>7){
                    motion+=d-7;
                    int dr=r-previous[i+2],dg=g-previous[i+1],db=b-previous[i];
                    red+=dr;green+=dg;blue+=db;
                    total+=Math.Abs(dr)+Math.Abs(dg)+Math.Abs(db);
                }
                if(d>18){changed++;spot.Add(i/4,w,h,d);}
                if(d>65)large++;
            }
            // A black surface with only its title bar visible may be blocked. Never
            // compare the next valid image against such a frame.
            if(visible<n*.5||lit<visible*.001||!centerLit)return Invalid();
            var cue=new WatchCue{
                Brightness=light/(visible*255),Warmth=balance/(visible*255),
                Saturation=saturation/visible,Motion=motion/(n*248)
            };
            double jump=first?0:Math.Abs(cue.Brightness-lastLight);
            double area=(double)changed/n;
            // A global fade or color wash changes nearly all pixels in
            // the same way, without implying movement across the screen.
            bool fade=area>.9&&Math.Abs(red)+Math.Abs(green)+Math.Abs(blue)>.93*total;
            int sign=!fade&&area>=.005&&cue.Motion>.002?Shift(bgra):0;
            // Strongly aligned pans can change almost every pixel. Avoid
            // classifying these as edits even on the first moving frame.
            double abrupt=Math.Max(jump,Math.Min(cue.Motion,large/(double)n));
            cue.Suddenness=sign==0?Unit(abrupt-noiseFloor*.65):0;
            bool cut=cue.Suddenness>=.26&&(jump>=.23||large>=n*.45);
            if(!cut)noiseFloor+=.15*(Math.Min(.25,cue.Motion)-noiseFloor);
            bool warmup=seconds-started<WarmupSeconds;
            int tone=cue.Warmth>.14?1:cue.Warmth<-.14?-1:cue.Saturation>.44?2:0;
            if(tone!=candidateTone){candidateTone=tone;toneSince=seconds;}
            bool tint=seconds-toneSince>=1&&tone!=stableTone;
            if(warmup||cut||(tint&&tone==0))stableTone=tone;

            if(warmup){
                cue.Kind=WatchKind.Warmup;
            }else if(cut){
                double gap=seconds-lastCut;
                bool burst=gap<=MergeSeconds;
                cutRate=burst?Math.Min(4,1/Math.Max(.25,gap)):0;
                cue.Kind=burst?WatchKind.Rhythm:WatchKind.Cut;
                cue.Strength=Score(18+76*cue.Suddenness);
                cue.Fresh=!burst;
                lastCut=seconds;
                moving=lastMovement=double.NegativeInfinity;following=false;
            }else{
                bool active=!fade&&area>=.005&&cue.Motion>.002;
                if(active){
                    if(seconds-lastMovement>.55){moving=seconds;following=false;}
                    lastMovement=seconds;
                }
                if(seconds-lastMovement>.55)following=false;
                if(active&&seconds-moving>=.22&&seconds-lastCut>.5){
                    cue.Kind=WatchKind.Motion;
                    cue.Direction=sign==direction?sign:0;
                    cue.Strength=Score(14+Math.Sqrt(cue.Motion)*80+area*20);
                    cue.Fresh=!following;following=true;
                }else if(following){
                    cue.Kind=WatchKind.Motion;
                }else if(tint&&tone!=0&&seconds-lastCut>MergeSeconds){
                    stableTone=tone;cue.Kind=WatchKind.Color;
                    cue.Strength=Score(12+16*cue.Saturation+12*Math.Abs(cue.Warmth));
                    cue.Fresh=true;
                }else cue.Kind=WatchKind.Still;
            }
            spot.Finish(cue,w,h,!warmup&&!cut&&!fade&&area>=.005&&cue.Motion>.002&&seconds-lastCut>.5,area);
            cue.Rhythm=seconds-lastCut<=MergeSeconds?cutRate:0;
            direction=warmup||cut?0:sign;
            Buffer.BlockCopy(bgra,0,previous,0,bgra.Length);
            return Stamp(cue,seconds);
        }
    }
}
