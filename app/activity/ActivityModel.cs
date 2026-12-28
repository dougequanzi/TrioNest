using System;

namespace Nest {
    internal enum JobState { Unknown,Running,Waiting,Done,Cancelled,Failed }

    // Only normalized metadata crosses the provider boundary. No prompts, paths or task descriptions.
    internal sealed class WorkSignal {
        internal readonly JobState State;
        internal readonly DateTime Utc;
        internal readonly string Key,Via;
        internal WorkSignal(JobState state,DateTime utc,string key,string via){
            State=state;Utc=utc==default(DateTime)?utc:utc.ToUniversalTime();
            Key=key??"";Via=via??"";
        }
        internal static WorkSignal Unknown(string reason){
            return new WorkSignal(JobState.Unknown,default(DateTime),"",reason);
        }
        internal bool Active {get{return State==JobState.Running||State==JobState.Waiting;}}
        internal bool Expired(DateTime utc){
            return utc-Utc>(Active?TimeSpan.FromMinutes(45):TimeSpan.FromHours(24));
        }
        internal bool Terminal {get{return !Active&&State!=JobState.Unknown;}}
    }
}
