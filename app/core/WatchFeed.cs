using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Nest {
    internal enum WatchStatus { Active, Minimized, Interrupted, NoSignal, Closed, Denied, Fullscreen, ResizeTimeout, Blank }

    // Timers apply only to the original, still verified capture. No reader restarts.
    internal sealed class WatchContinuity {
        double deadline,resize=-1,blank=-1;
        bool established;
        internal WatchContinuity(double start){deadline=start+4;}
        internal WatchStatus Sample(double t,bool received,bool resized,bool invalid){
            if(received&&!invalid){
                established=true;resize=blank=-1;deadline=double.PositiveInfinity;
                return WatchStatus.Active;
            }
            if(invalid){
                if(!established)return WatchStatus.Blank;
                if(blank<0)blank=t;
            }
            if(blank>=0&&t-blank>=1.5)return WatchStatus.Blank;
            if(resized){
                if(resize<0)resize=t;
                deadline=Math.Min(t+4,resize+15);
            }
            if(t>=deadline)return resize<0?WatchStatus.NoSignal:WatchStatus.ResizeTimeout;
            return WatchStatus.Active;
        }
    }

    // Count successful WGC reads, never heartbeats or UI refreshes. By the
    // end of warm-up the rolling two-second window is already complete.
    internal sealed class WatchRate {
        readonly double[] times=new double[8];
        int count,head;
        internal void Stamp(WatchCue cue,double t,bool received){
            if(!cue.HasSample){count=head=0;return;}
            while(count>0&&t-times[head]>=2){head=(head+1)%times.Length;count--;}
            if(received&&count<times.Length){
                times[(head+count)%times.Length]=t;
                count++;
            }
            cue.Hz=count*.5;
        }
    }

    // No frame queue. Only a completed measurement crosses to the UI thread.
    internal sealed class WatchFeed : IDisposable {
        readonly WatchWindow target;
        internal readonly bool AllowFullscreen;
        readonly Task worker;
        readonly ManualResetEvent quit=new ManualResetEvent(false);
        readonly Stopwatch clock=new Stopwatch();
        long heartbeat;
        volatile WatchCue latest;
        volatile WatchStatus status;
        volatile bool stopping;
        internal WatchStatus Status { get{return status;} }
        internal WatchCue Latest { get{return latest;} }
        internal double Seconds { get{return clock.Elapsed.TotalSeconds;} }
        internal bool Finished { get{return worker.IsCompleted;} }
        internal void Heartbeat(){Interlocked.Exchange(ref heartbeat,clock.ElapsedMilliseconds);}

        [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(uint flags,bool inherit,uint access);
        [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern bool GetUserObjectInformation(IntPtr desktop,int info,StringBuilder name,int bytes,out int needed);
        internal static bool Interactive(){
            IntPtr desktop=OpenInputDesktop(0,false,1);
            if(desktop==IntPtr.Zero)return false;
            try{
                var name=new StringBuilder(128);int bytes;
                return GetUserObjectInformation(desktop,2,name,name.Capacity*2,out bytes)&&
                       name.ToString().Equals("Default",StringComparison.OrdinalIgnoreCase);
            }finally{CloseDesktop(desktop);}
        }

        internal WatchFeed(WatchWindow authorized,bool allowFullscreen){
            target=authorized;AllowFullscreen=allowFullscreen;
            // A fresh Framework Thread retains native handles until finalization.
            // Reuse an MTA pool worker. The synchronous Run body owns all capture
            // objects on that single thread and never reuses a previous session.
            clock.Start();
            try{worker=Task.Run((Action)Run);}
            catch{quit.Dispose();throw;}
        }
        double adjustingSince=-1;
        bool Ready(WatchCapture capture){
            if(stopping)return false;
            Rectangle bounds;
            var state=target.Check(out bounds,AllowFullscreen);
            if(state==WatchCondition.Ended||capture.Closed)status=WatchStatus.Closed;
            else if(state==WatchCondition.Pause)status=WatchStatus.Minimized;
            else if(state==WatchCondition.Fullscreen)status=WatchStatus.Fullscreen;
            else if(clock.ElapsedMilliseconds-Interlocked.Read(ref heartbeat)>3000||!Interactive())
                status=WatchStatus.Interrupted;
            else if(state==WatchCondition.Adjusting){
                if(adjustingSince<0)adjustingSince=Seconds;
                if(Seconds-adjustingSince>=1.25)status=WatchStatus.ResizeTimeout;
            }else adjustingSince=-1;
            return !stopping&&status==WatchStatus.Active;
        }
        bool AwaitGeometry(WatchCapture capture){
            while(Ready(capture)){
                if(adjustingSince<0)return true;
                if(quit.WaitOne(60))break;
            }
            return false;
        }
        void Run(){
            var features=new WatchFeatures();
            var rate=new WatchRate();
            bool started=false;
            try{
                if(stopping)return;
                if(Thread.CurrentThread.GetApartmentState()!=ApartmentState.MTA)throw new InvalidOperationException();
                using(var capture=new WatchCapture()){
                    if(!AwaitGeometry(capture))return;
                    capture.Prepare(target.Handle);
                    if(!AwaitGeometry(capture))return;
                    capture.Start();started=true;
                    double next=0;
                    var continuity=new WatchContinuity(Seconds);
                    while(Ready(capture)){
                        if(adjustingSince>=0){
                            features.Clear();latest=new WatchCue{Kind=WatchKind.Warmup};
                            if(!AwaitGeometry(capture))break;
                        }
                        double t=Seconds;
                        if(t<next){
                            if(quit.WaitOne(Math.Max(1,Math.Min(85,(int)Math.Ceiling((next-t)*1000)))))break;
                            continue;
                        }
                        next=t+.25;
                        WatchCue cue;
                        bool received=capture.TryRead();
                        if(received){
                            try{
                                if(!Ready(capture))break;
                                if(adjustingSince>=0){
                                    features.Clear();latest=new WatchCue{Kind=WatchKind.Warmup};continue;
                                }
                                var s=capture.Surface;
                                cue=features.Push(s.Pixels,s.Width,s.Height,t);
                            }finally{capture.Surface.Clear();}
                        }else{
                            // WGC only delivers changed frames on some systems. A still
                            // shot is not an error. Never retrigger the last movement.
                            if(capture.Resized)features.Clear();
                            cue=features.Unchanged(t);
                        }
                        bool invalid=cue.Kind==WatchKind.Invalid;
                        status=continuity.Sample(t,received,capture.Resized,invalid);
                        if(status!=WatchStatus.Active)break;
                        // Invalid frames have already erased the comparison buffer.
                        if(invalid)cue=new WatchCue{Kind=WatchKind.Warmup};
                        rate.Stamp(cue,t,received);
                        if(!stopping)latest=cue;
                    }
                }
            }catch(UnauthorizedAccessException){
                status=WatchStatus.Denied;
            }catch(Exception){
                // Never send capture errors, names, titles or frames to crash diagnostics.
                if(status==WatchStatus.Active)status=started?WatchStatus.NoSignal:WatchStatus.Denied;
            }finally{
                features.Clear();latest=null;
                if(status==WatchStatus.Active)status=WatchStatus.Interrupted;
                clock.Stop();
                lock(quit){quit.Dispose();}
            }
        }
        internal void RequestStop(){
            stopping=true;
            lock(quit){try{quit.Set();}catch(ObjectDisposedException){}}
        }
        public void Dispose(){
            RequestStop();
            // No blocking call into the UI from the worker, including during teardown.
            worker.Wait(850);
            latest=null;
        }
    }
}
