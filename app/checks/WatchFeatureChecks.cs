using System;

using System.Runtime.InteropServices;

namespace Nest {
    internal sealed partial class Room {
        // Only generated pixels are used here. These checks never request a capture.
        static byte[] WatchSolid(int width,int height,int r,int g,int b){
            var a=new byte[width*height*4];
            for(int i=0;i<a.Length;i+=4){
                a[i]=(byte)b;a[i+1]=(byte)g;a[i+2]=(byte)r;a[i+3]=255;
            }
            return a;
        }
        static byte[] WatchStripe(int x){
            var a=WatchSolid(80,48,36,36,36);
            for(int y=7;y<42;y++)for(int j=x;j<x+12;j++){
                int k=(80*y+j)*4;a[k]=a[k+1]=a[k+2]=221;
            }
            return a;
        }
        static void CopyWatchSample(WatchSampler sampler,byte[] sample,int pitch){
            var pin=GCHandle.Alloc(sample,GCHandleType.Pinned);
            try{sampler.Copy(pin.AddrOfPinnedObject(),pitch);}
            finally{pin.Free();}
        }
        void CheckWatchSampling(){
            var tiny=new WatchSampler(2,2);
            var padded=new byte[]{1,2,3,4,5,6,7,8,99,99,99,9,10,11,12,13,14,15,16,99,99,99};
            CopyWatchSample(tiny,padded,11);
            bool exact=tiny.Width==2&&tiny.Height==2;
            for(int i=0;i<tiny.Pixels.Length;i++)exact&=tiny.Pixels[i]==i+1;
            Require(exact,"watch: no upscaling, padding or alpha loss on a small surface");

            const int pitch=321*4+13;
            var rows=new byte[pitch*5];
            for(int y=0;y<5;y++)for(int x=0;x<321;x++){
                int i=y*pitch+x*4;
                rows[i]=(byte)(100*(x%2));rows[i+1]=(byte)(201*(y%2));
                rows[i+2]=(byte)(x==320?200:0);rows[i+3]=(byte)(y%2==0?205:255);
            }
            var scaled=new WatchSampler(321,5);
            var buffer=scaled.Pixels;
            CopyWatchSample(scaled,rows,pitch);
            bool averaged=scaled.Width==160&&scaled.Height==2;
            for(int i=0;i<buffer.Length;i+=4)
                averaged&=buffer[i]==50&&buffer[i+1]==101&&buffer[i+2]==(i/4%160==159?100:0)&&buffer[i+3]==230;
            Require(averaged,"watch: centred 2x2 BGRA mean includes odd last row and column without reading padding");
            scaled.Clear();
            bool wiped=Array.TrueForAll(buffer,b=>b==0);
            CopyWatchSample(scaled,rows,pitch);
            Require(wiped&&ReferenceEquals(buffer,scaled.Pixels)&&buffer[0]==50,"watch: thumbnail cleared and reused");
            int rejected=0;
            foreach(int bad in new[]{321*4-1,int.MaxValue}){
                try{CopyWatchSample(scaled,rows,bad);}
                catch(InvalidOperationException){rejected++;}
            }
            try{scaled.Copy(IntPtr.Zero,pitch);}
            catch(InvalidOperationException){rejected++;}
            Require(rejected==3&&Array.TrueForAll(buffer,b=>b==0),"watch: bad mapped layouts rejected and stale pixels erased");

            var stripe=new byte[320*4];stripe[stripe.Length-1]=255;
            foreach(bool vertical in new[]{true,false}){
                var thin=vertical?new WatchSampler(1,320):new WatchSampler(320,1);
                CopyWatchSample(thin,stripe,vertical?4:320*4);
                Require(thin.Pixels.Length==640&&thin.Pixels[639]==128,
                    "watch: single-pixel axis uses the same tap twice "+vertical);
            }
        }
        sealed class WatchOptionsSample {
            internal bool Enabled,Ignore;
            internal Exception SetFailure,GetFailure;
            public bool IncludeSecondaryWindows {
                get{if(GetFailure!=null)throw GetFailure;return Enabled;}
                set{if(SetFailure!=null)throw SetFailure;if(!Ignore)Enabled=value;}
            }
        }
        void CheckWatchOptions(){
            var property=typeof(WatchOptionsSample).GetProperty("IncludeSecondaryWindows");
            var sample=new WatchOptionsSample{Enabled=true};
            WatchCapture.ExcludeSecondaryWindows(sample,property);
            Require(!sample.Enabled,"watch: secondary windows explicitly disabled and verified");
            WatchCapture.ExcludeSecondaryWindows(sample,null);
            foreach(var unsupported in new Exception[]{new NotImplementedException(),new NotSupportedException(),
                new MissingMethodException(),new COMException("",unchecked((int)0x80004002)),
                new COMException("",unchecked((int)0x80004001)),new COMException("",unchecked((int)0x80070032))}){
                sample.SetFailure=sample.GetFailure=unsupported;
                WatchCapture.ExcludeSecondaryWindows(sample,property);
            }
            Require(!sample.Enabled,"watch: single-window default survives missing metadata and legacy WinRT interfaces");
            int blocked=0;
            foreach(var failure in new Exception[]{new UnauthorizedAccessException(),
                new COMException("",unchecked((int)0x80070005)),new InvalidOperationException()}){
                foreach(bool onRead in new[]{false,true}){
                    sample.SetFailure=onRead?null:failure;
                    sample.GetFailure=onRead?failure:null;
                    try{WatchCapture.ExcludeSecondaryWindows(sample,property);}
                    catch(System.Reflection.TargetInvocationException ex){if(ex.InnerException==failure)blocked++;}
                }
            }
            sample=new WatchOptionsSample{Enabled=true,Ignore=true};
            try{WatchCapture.ExcludeSecondaryWindows(sample,property);}
            catch(InvalidOperationException){blocked++;}
            Require(blocked==7,"watch: denied access, unexpected errors and true readback prevent capture");
        }
        void CheckWatchFeatures(){
            CheckWatchSampling();CheckWatchOptions();
            var f=new WatchFeatures();
            var grey=WatchSolid(80,48,65,65,65);
            var white=WatchSolid(80,48,245,245,245);
            bool quiet=true;
            for(int i=0;i<8;i++){
                var startup=f.Push(i%2==0?white:grey,80,48,i*.25);
                quiet&=startup.Kind==WatchKind.Warmup&&!startup.Fresh;
            }
            var v=f.Push(grey,80,48,2);
            Require(quiet&&v.Kind==WatchKind.Still&&!v.Fresh&&v.Duration==0,"watch: two-second baseline suppresses initial shocks");
            Array.Clear(grey,0,grey.Length);
            grey=WatchSolid(80,48,65,65,65);
            v=f.Push(grey,80,48,2.25);
            Require(v.Motion==0&&v.Duration==.25&&Math.Abs(v.Brightness-65/255.0)<.001,
                "watch: previous sample survives caller buffer reuse without retaining the caller's array");
            v=f.Push(white,80,48,2.5);
            Require(v.Kind==WatchKind.Cut&&v.Fresh&&v.Strength>=40&&v.Strength<=80&&v.Suddenness>.6&&v.Direction==0,
                "watch: abrupt brightness jump produces one bounded cue");
            bool merged=true;
            for(int i=1;i<=12;i++){
                v=f.Push(i%2==1?grey:white,80,48,2.5+.25*i);
                merged&=v.Kind==WatchKind.Rhythm&&!v.Fresh&&v.Rhythm==4;
            }
            Require(merged,"watch: continuous cuts share one event");
            for(int i=1;i<=8;i++)v=f.Push(white,80,48,5.5+.25*i);
            Require(v.Kind==WatchKind.Still&&v.Duration>1&&v.Rhythm==0&&!v.Fresh,"watch: quiet images settle without an end-of-video claim");
            v=f.Push(grey,80,48,7.75);
            Require(v.Kind==WatchKind.Cut&&v.Fresh,"watch: a later independent cut can start a new event");

            foreach(int direction in new[]{-1,1}){
                f.Clear();
                for(int i=0;i<=8;i++)f.Push(WatchStripe(34),80,48,i*.25);
                int fresh=0;
                bool moving=true;
                for(int i=1;i<=8;i++){
                    v=f.Push(WatchStripe(34+3*i*direction),80,48,2+.25*i);
                    if(v.Fresh)fresh++;
                    if(i>1)moving&=v.Kind==WatchKind.Motion&&v.Direction==direction&&v.Motion>.01;
                }
                Require(moving&&fresh==1&&v.Duration>=1,"watch: motion direction and one onset "+direction);
                for(int i=1;i<=6;i++)v=f.Push(WatchStripe(34+24*direction),80,48,4+.25*i);
                Require(v.Kind==WatchKind.Still&&v.Direction==0&&!v.Fresh,"watch: no stale movement direction "+direction);
            }
            foreach(int polarity in new[]{-1,1}){
                f.Clear();
                for(int i=0;i<=8;i++)f.Push(grey,80,48,i*.25);
                int changes=0;
                for(int i=1;i<=16;i++){
                    int d=Math.Min(100,i*20);
                    var color=WatchSolid(80,48,polarity>0?65+d:65,65,polarity<0?65+d:65);
                    v=f.Push(color,80,48,2+.25*i);
                    if(v.Fresh)changes+=v.Kind==WatchKind.Color?1:100;
                }
                Require(changes==1&&v.Kind==WatchKind.Still&&v.Warmth*polarity>.35&&v.Saturation>.55,
                    "watch: sustained tint gives one mild cue and no content label "+polarity);
            }
            v=f.Push(WatchSolid(90,160,42,42,42),90,160,6.25);
            Require(v.Kind==WatchKind.Warmup&&!v.Fresh,"watch: portrait resize resets the baseline");
            Require(f.Push(null,80,48,7).Kind==WatchKind.Invalid&&
                f.Push(white,80,47,7).Kind==WatchKind.Invalid&&
                f.Push(WatchSolid(161,3,100,100,100),161,3,7).Kind==WatchKind.Invalid&&
                f.Push(white,80,48,double.NaN).Kind==WatchKind.Invalid,"watch: invalid sample layout or timestamp rejected");
            Require(f.Push(new byte[grey.Length],80,48,7).Kind==WatchKind.Invalid&&
                f.Push(WatchSolid(80,48,0,0,0),80,48,7.25).Kind==WatchKind.Invalid&&
                f.Push(white,80,48,7.5).Kind==WatchKind.Warmup,"watch: transparent or black returns cannot trigger a scare");
            f.Clear();
            Require(f.Push(grey,80,48,30).Kind==WatchKind.Warmup&&f.Push(white,80,48,33).Kind==WatchKind.Warmup,
                "watch: explicit clear and stale signal both discard the old image");
            var covered=WatchSolid(80,48,0,0,0);
            Array.Copy(white,covered,80*7*4);
            Require(f.Push(covered,80,48,33.25).Kind==WatchKind.Invalid,
                "watch: title bar alone over a blank video cannot generate a cut");
            Require(f.Unchanged(34).Kind==WatchKind.Warmup&&f.Unchanged(37).Kind==WatchKind.Warmup,
                "watch: a source without an initial sample cannot leave warmup");
            var sampled=f.Push(WatchSolid(80,48,48,62,124),80,48,38);
            for(int i=1;i<=12;i++)v=f.Unchanged(38+i*.25);
            Require(v.Kind==WatchKind.Still&&v.Duration==1&&!v.Fresh&&v.Motion==0&&
                v.Warmth==sampled.Warmth&&v.Saturation==sampled.Saturation&&v.Brightness==sampled.Brightness,
                "watch: static source heartbeats finish warmup and retain only static measurements");
            var transition=f.Push(white,80,48,41.25);
            v=f.Unchanged(41.5);
            Require(transition.Kind==WatchKind.Cut&&transition.Fresh&&!v.Fresh&&v.Kind==WatchKind.Still&&v.Strength==0,
                "watch: compare a new frame against the held sample without replaying the cut");
            Require(f.Unchanged(43.25).Kind==WatchKind.Warmup&&f.Push(grey,80,48,43.5).Kind==WatchKind.Warmup&&
                f.Unchanged(42).Kind==WatchKind.Warmup&&f.Push(white,80,48,42.25).Kind==WatchKind.Warmup,
                "watch: missed heartbeats and backward time require a fresh baseline");
            f.Clear();
        }
    }
}
