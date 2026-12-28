using System;
using System.Collections.Generic;

namespace Nest {
    // One reader per service. Carry a shift across polls only if the sets of active
    // tasks overlap. A newer completion from some other conversation cannot end it.
    internal sealed class WorkBatch {
        HashSet<string> previous=new HashSet<string>();
        string shift;
        internal WorkSignal Select(IEnumerable<WorkSignal> signals,DateTime utc,bool incomplete,string unknown){
            var running=new HashSet<string>();
            WorkSignal wait=null,active=null,ended=null;
            foreach(var s in signals){
                if(s==null||s.State==JobState.Unknown||s.Utc==default(DateTime)||
                   s.Utc>utc.AddSeconds(10)||s.Expired(utc))continue;
                if(s.State==JobState.Waiting){
                    if(wait==null||s.Utc>wait.Utc)wait=s;
                }else if(s.State==JobState.Running){
                    running.Add(s.Key);
                    if(active==null||s.Utc>active.Utc)active=s;
                }else if(s.Terminal&&(ended==null||s.Utc>ended.Utc||
                         s.Utc==ended.Utc&&(int)s.State>(int)ended.State)){
                    // At equal times failure or cancellation takes precedence over success.
                    ended=s;
                }
            }
            if(!previous.Overlaps(running))shift=active==null?null:active.Key;
            previous=running;
            if(wait!=null)return wait;
            if(active!=null)return active.Key==shift?active:new WorkSignal(JobState.Running,active.Utc,shift,active.Via);
            // A busy reader or a partial scan is not positive evidence of completion.
            return incomplete||ended==null?WorkSignal.Unknown(unknown):ended;
        }
    }
}
