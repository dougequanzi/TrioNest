using System;
using System.Collections.Generic;
using System.Linq;

namespace Nest {
    // Snapshots are constructed on a worker and published once. They are never serialized into the profile.
    internal sealed class QuotaWindow {
        internal string Group,Label;
        internal double? Remaining;
        internal DateTime? ResetUtc;
        internal bool Expired(DateTime utc){return ResetUtc.HasValue&&ResetUtc.Value<=utc;}
    }
    internal sealed class QuotaSnapshot {
        internal DateTime UpdatedUtc;
        internal DateTime? FirstReadingUtc;
        internal string Source="",Notice="",Error="",Currency="";
        internal decimal? Balance,Today;
        internal readonly SortedDictionary<DateTime,decimal> Days=new SortedDictionary<DateTime,decimal>();
        internal readonly List<QuotaWindow> Windows=new List<QuotaWindow>();
        internal static QuotaSnapshot Missing(string reason){
            return new QuotaSnapshot{Error=reason};
        }
        internal bool HasValues {
            get {return Balance.HasValue||Today.HasValue||Days.Count>0||Windows.Any(w=>w.Remaining.HasValue);}
        }
    }
}
