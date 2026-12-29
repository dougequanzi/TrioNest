namespace Nest {
    // These short-lived values never include a window, caption, pixels or chat.
    internal enum WatchPhase { Off, Starting, Live, Paused }

    internal sealed class WatchActor {
        internal bool Invited,Watching;
        internal string Pose,Cloud,Action,Focus,Reason,Last;
        internal double[] Levels=new double[6];
        internal double Ago=-1;
    }

    internal sealed class WatchSnapshot {
        internal WatchPhase Phase;
        internal bool Blocked,HasSample;
        internal string Status,Signal;
        internal double Seconds,Hz,Brightness,Motion,Suddenness,Warmth,Saturation;
        internal int Direction;
        internal WatchActor[] Actors={new WatchActor(),new WatchActor(),new WatchActor()};
    }
}
