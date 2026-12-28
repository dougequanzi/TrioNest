using System;
using System.Diagnostics;
using System.Threading;

namespace Nest {
    // Independent readers. Constructors and all source I/O execute off the WinForms thread.
    internal sealed class ActivityHub:IDisposable {
        internal static readonly WorkSignal Starting=WorkSignal.Unknown("正在检查本机记录");
        static readonly WorkSignal Off=WorkSignal.Unknown("工作状态联动已关闭");
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly object gate=new object();
        readonly Func<int,Func<WorkSignal>> factory;
        sealed class Slot {
            internal WorkSignal Current;
            internal Func<WorkSignal> Read;
            internal bool Busy;
            internal int Generation;
            internal double Next;
        }
        readonly Slot[] slots={new Slot(),new Slot(),new Slot()};
        int change;
        bool enabled,disposed;
        internal static Func<WorkSignal> Provider(int id){
            switch(id){
                case 0:return new CodexActivity().Read;
                case 1:return new DshActivity().Read;
                case 2:return new AntiActivity().Read;
                default:throw new ArgumentOutOfRangeException("id");
            }
        }
        internal ActivityHub(bool on,Func<int,Func<WorkSignal>> create){
            enabled=on;factory=create;
            foreach(var s in slots)s.Current=on?Starting:Off;
        }
        internal bool Enabled {get{lock(gate)return enabled;}}
        internal int Revision {get{lock(gate)return change;}}
        internal bool Busy {get{lock(gate)return slots[0].Busy||slots[1].Busy||slots[2].Busy;}}
        internal WorkSignal Get(int id){lock(gate)return slots[id].Current;}
        internal void Enable(bool on){
            lock(gate){
                if(disposed||on==enabled)return;
                change++;enabled=on;
                foreach(var s in slots){s.Generation++;s.Current=on?Starting:Off;s.Read=null;s.Next=0;}
            }
        }
        internal void Rebase(int id=-1){
            lock(gate){
                if(!enabled||disposed)return;
                change++;
                for(int i=0;i<slots.Length;i++)if(id<0||i==id){
                    var slot=slots[i];slot.Generation++;slot.Current=Starting;slot.Next=0;
                }
            }
        }
        internal void RequestAll(bool force){
            for(int i=0;i<3;i++)Request(i,force);
        }
        internal void Request(int id,bool force){
            int ticket;
            var slot=slots[id];
            lock(gate){
                if(!enabled||disposed||slot.Busy||(!force&&clock.Elapsed.TotalSeconds<slot.Next))return;
                ticket=slot.Generation;slot.Busy=true;
            }
            ThreadPool.QueueUserWorkItem(delegate{
                Func<WorkSignal> read;
                lock(gate){
                    if(ticket!=slot.Generation||!enabled||disposed){slot.Busy=false;return;}
                    read=slot.Read;
                }
                WorkSignal result=null;
                try{
                    if(read==null)read=factory(id);
                    result=Valid(read(),DateTime.UtcNow);
                }catch(Exception){result=WorkSignal.Unknown("暂时无法读取工作状态");}
                lock(gate){
                    slot.Busy=false;
                    if(ticket!=slot.Generation||!enabled||disposed)return;
                    slot.Read=read;
                    if(!Same(slot.Current,result)){
                        slot.Current=result;change++;
                    }
                    slot.Next=clock.Elapsed.TotalSeconds+2.5;
                }
            });
        }
        internal static bool Same(WorkSignal a,WorkSignal b){
            return a==b||(a!=null&&b!=null&&a.Utc==b.Utc&&a.State==b.State&&a.Key==b.Key&&a.Via==b.Via);
        }
        internal static WorkSignal Valid(WorkSignal s,DateTime utc){
            if(s==null)return WorkSignal.Unknown("暂时没有工作记录");
            if(s.State==JobState.Unknown)return s;
            if(s.Utc==default(DateTime)||s.Utc>utc.AddSeconds(10)||!Enum.IsDefined(typeof(JobState),s.State))
                return WorkSignal.Unknown("工作记录时间异常");
            if(s.Expired(utc))
                return WorkSignal.Unknown(s.Active?"事件已过期，等待更新":"近一天没有新任务记录");
            return s;
        }
        public void Dispose(){
            lock(gate){Enable(false);disposed=true;}
        }
    }

    // The first sample is a baseline. Never celebrate an old result on startup or after suppression.
    internal sealed class WorkTrack {
        internal WorkSignal Signal;
        internal double Began,End,SpeakUntil;
        internal bool HasCue;
        internal long Events;
        bool primed;
        DateTime newest,baseline;
        string lastKey="";
        JobState lastState;
        internal void Reset(){
            Signal=null;primed=false;HasCue=false;Began=End=SpeakUntil=0;
            baseline=newest=default(DateTime);lastKey="";lastState=JobState.Unknown;
        }
        internal void Observe(WorkSignal s,double now,DateTime utc,bool visible){
            if(!visible){Reset();return;}
            if(baseline==default(DateTime))baseline=utc;
            if(ReferenceEquals(s,Signal))return;
            Signal=s;
            if(s.State==JobState.Unknown){
                End=SpeakUntil=0;HasCue=false;
                if(s!=ActivityHub.Starting)primed=true;
                return;
            }
            bool duplicate=s.State==lastState&&s.Key==lastKey;
            bool late=s.Utc<newest;
            bool changed=!duplicate&&!late;
            if(!duplicate||s.Active&&End!=double.MaxValue){
                Began=now;End=s.Active?double.MaxValue:0;HasCue=false;
                bool recent=s.Utc>=baseline&&utc-s.Utc<=TimeSpan.FromSeconds(16);
                if(changed&&primed&&recent){
                    if(s.Terminal)End=now+6;
                    Events++;HasCue=true;SpeakUntil=now+5;
                }
            }
            // Falling back to an older, still active task is valid. Do not announce it as new.
            lastKey=s.Key;lastState=s.State;
            if(!late)newest=s.Utc;
            primed=true;
        }
        internal JobState Acting(double now){
            return Signal!=null&&now<End?Signal.State:JobState.Unknown;
        }
    }
}
