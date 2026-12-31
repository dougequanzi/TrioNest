using System;

namespace Nest {
    // Per-invitation scratch only. Each bin holds the weight of changed pixels.
    // Neither the grid nor any image leaves the capture worker.
    internal sealed class WatchSpot {
        const int Columns=12,Rows=8;
        readonly int[] bins=new int[Columns*Rows];
        readonly int[] raw=new int[Columns*Rows];
        readonly int[] lines=new int[Columns*160];
        int mass,count;
        bool candidate;
        double previousX,previousY;
        internal void Reset(){
            Begin();candidate=false;previousX=previousY=0;
        }
        internal void Begin(){
            Array.Clear(bins,0,bins.Length);
            Array.Clear(raw,0,raw.Length);
            Array.Clear(lines,0,lines.Length);
            mass=count=0;
        }
        // Scrolling comments often occupy several thin rows near the top.
        // Fade their influence from 10% to 40% of the window height. A tall
        // subject can still win here, even without motion lower in the frame.
        static double RowWeight(int y,int h){
            return Math.Min(1,.1+3*(y/(double)h-.1));
        }
        internal void Add(int index,int w,int h,int difference){
            int y=index/w,x=index-y*w;
            // Keep the title strip, edge controls and usual subtitle band out
            // of the point estimate. They still enter the overall motion level.
            if(y*10<h||y*10>=8*h||x*24<w||x*24>=23*w)return;
            int weight=Math.Min(96,difference-18);
            int col=x*Columns/w,cell=(y*Rows/h)*Columns+col;
            raw[cell]+=weight;
            if(y*5<2*h)weight=Math.Max(1,(int)Math.Round(weight*RowWeight(y,h)));
            bins[cell]+=weight;
            lines[y*Columns+col]+=weight;
            mass+=weight;count++;
        }
        internal void Finish(WatchCue cue,int w,int h,bool active,double fraction){
            if(!active||fraction>.43||count<Math.Max(5,w*h/400)){
                candidate=false;return;
            }
            // Take the strongest neighbourhood, not the midpoint of two
            // equally busy distant objects. Diffuse pans have no clear winner.
            int best=0,bestRow=0,bestCol=0;
            for(int row=1;row<Rows-1;row++)for(int col=1;col<Columns-1;col++){
                int total=0;
                for(int j=row-1;j<=row+1;j++)for(int i=col-1;i<=col+1;i++)
                    total+=bins[j*Columns+i];
                if(total>best){best=total;bestCol=col;bestRow=row;}
            }
            if(best<.54*mass||best==0){candidate=false;return;}
            // A thin scrolling line plus distant noise can have a tall
            // bounding box. Count meaningful rows of the winning patch only.
            double rows=0;
            for(int y=0;y<h;y++)if(Math.Abs(y*Rows/h-bestRow)<=1){
                int k=y*Columns+bestCol;
                if((lines[k-1]+lines[k]+lines[k+1])*h>=best)rows+=RowWeight(y,h);
            }
            if(rows<Math.Max(3,h/18)){candidate=false;return;}
            // Use the original centroid once a patch wins. Weighting it a
            // second time would pull real upper subjects down the screen.
            int sum=0,xSum=0,ySum=0;
            for(int j=bestRow-1;j<=bestRow+1;j++)for(int i=bestCol-1;i<=bestCol+1;i++){
                int weight=raw[j*Columns+i];
                sum+=weight;xSum+=i*weight;ySum+=j*weight;
            }
            double cx=(xSum/(double)sum+.5)/Columns,cy=(ySum/(double)sum+.5)/Rows;
            if(candidate&&Math.Abs(previousX-cx)<.23&&Math.Abs(previousY-cy)<.26&&cue.Kind==WatchKind.Motion){
                cue.HasSpot=true;
                cue.SpotX=.72*cx+.28*previousX;
                cue.SpotY=.72*cy+.28*previousY;
            }
            previousX=cx;previousY=cy;candidate=true;
        }
    }
}
