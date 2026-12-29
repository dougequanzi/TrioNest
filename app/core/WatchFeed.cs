using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Nest {
    internal enum WatchStatus { Active, Minimized, Interrupted, NoSignal, Closed, Denied }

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
        readonly Thread worker;
        readonly ManualResetEvent quit=new ManualResetEvent(false);
        readonly Stopwatch clock=new Stopwatch();
        long heartbeat;
        volatile WatchCue latest;
        volatile WatchStatus status;
        volatile bool stopping;
        internal WatchStatus Status { get{return status;} }
        internal WatchCue Latest { get{return latest;} }
        internal double Seconds { get{return clock.Elapsed.TotalSeconds;} }
        internal bool Finished { get{return !worker.IsAlive;} }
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

        internal WatchFeed(WatchWindow authorized){
            target=authorized;
            worker=new Thread(Run){IsBackground=true,Name="TrioNest.Window"};
            worker.SetApartmentState(ApartmentState.MTA);
            clock.Start();worker.Start();
        }
        bool Ready(WatchCapture capture){
            if(stopping)return false;
            Rectangle bounds;
            var state=target.Check(out bounds);
            if(state==WatchCondition.Ended||capture.Closed)status=WatchStatus.Closed;
            else if(state!=WatchCondition.Ready)status=WatchStatus.Minimized;
            else if(clock.ElapsedMilliseconds-Interlocked.Read(ref heartbeat)>3000||!Interactive())
                status=WatchStatus.Interrupted;
            return !stopping&&status==WatchStatus.Active;
        }
        void Run(){
            var features=new WatchFeatures();
            var rate=new WatchRate();
            bool started=false;
            try{
                using(var capture=new WatchCapture()){
                    if(!Ready(capture))return;
                    capture.Prepare(target.Handle);
                    if(!Ready(capture))return;
                    capture.Start();started=true;
                    double next=0,firstDeadline=Seconds+4;
                    while(Ready(capture)){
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
                                var s=capture.Surface;
                                cue=features.Push(s.Pixels,s.Width,s.Height,t);
                                // No elapsed-time limit for an established, verified source.
                                firstDeadline=double.PositiveInfinity;
                            }finally{capture.Surface.Clear();}
                        }else{
                            // WGC only delivers changed frames on some systems. A still
                            // shot is not an error. Never retrigger the last movement.
                            if(capture.Resized){
                                features.Clear();firstDeadline=t+4;
                                latest=new WatchCue{Kind=WatchKind.Warmup};
                            }
                            if(t>firstDeadline){status=WatchStatus.NoSignal;break;}
                            cue=features.Unchanged(t);
                        }
                        if(cue.Kind==WatchKind.Invalid){status=WatchStatus.NoSignal;break;}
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
            worker.Join(850);
            latest=null;
        }
    }
}
