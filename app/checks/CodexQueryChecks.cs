using System;
using System.Globalization;
using System.Text;

namespace Nest {
    internal sealed partial class Room {
        void CheckCodexQueries(){CodexActivity.CheckQueries(Require);}
    }

    internal sealed partial class CodexActivity {
        // Exercise the production query against two in-memory metadata tables. No user profile is opened.
        internal static void CheckQueries(Action<bool,string> require){
            IntPtr db=IntPtr.Zero;
            try{
                Check(sqlite3_open_v2(Encoding.UTF8.GetBytes(":memory:\0"),out db,6,IntPtr.Zero));
                Run(db,"ATTACH DATABASE ? AS desk",":memory:");
                long stamp=(long)(DateTime.UtcNow-Epoch).TotalSeconds-30;
                DateTime start=Epoch.AddSeconds(stamp);
                Action<string> sql=q=>Run(db,q.Replace("@t",stamp.ToString(CultureInfo.InvariantCulture)),null);
                sql("CREATE TABLE desk.threads(id TEXT PRIMARY KEY,source TEXT,archived INTEGER,attached_thread_parent_id TEXT,updated_at INTEGER)");
                sql("CREATE TABLE thread_turns(thread_id TEXT,turn_id TEXT,rollout_ordinal INTEGER,root_turn_id TEXT,first_user_item_id TEXT,status TEXT,started_at INTEGER,completed_at INTEGER)");
                sql("CREATE TABLE thread_items(thread_id TEXT,turn_id TEXT,rollout_ordinal INTEGER,item_id TEXT,item_type TEXT,created_at_ms INTEGER)");
                var reader=new CodexActivity();
                Func<int,WorkSignal> at=sec=>reader.Sample(db,start.AddSeconds(sec));
                sql(@"INSERT INTO desk.threads VALUES ('arch','cli',1,NULL,@t),('attached','cli',0,'other',@t),
                     ('bot','subagent',0,NULL,@t),('old','vscode',0,NULL,@t)");
                sql(@"INSERT INTO thread_turns VALUES
                     ('arch','r',1,'r','u','inProgress',@t,NULL),
                     ('attached','r',1,'r','u','inProgress',@t,NULL),
                     ('bot','r',1,'r','u','inProgress',@t,NULL),
                     ('child','r',1,'parent','u','inProgress',@t,NULL),
                     ('unverified','r',1,'r','u','inProgress',@t,NULL),
                     ('old','r',1,'r','u','inProgress',@t-30,NULL),
                     ('old','end',2,'end','u','completed',@t-20,@t-10)");
                sql(@"INSERT INTO thread_items SELECT thread_id,turn_id,1,'u',
                     CASE WHEN thread_id='unverified' THEN 'agentMessage' ELSE 'userMessage' END,
                     started_at*1000 FROM thread_turns");
                var old=at(0);
                require(old.State==JobState.Done&&old.Utc==start.AddSeconds(-10),
                    "Codex ignores archived, attached, noninteractive, child, unverified and superseded work");

                sql("INSERT INTO thread_turns VALUES ('a','a1',1,'a1','u','inProgress',@t,NULL)");
                sql("INSERT INTO thread_items VALUES ('a','a1',1,'u','userMessage',@t*1000)");
                var a=at(0);
                require(a.State==JobState.Running&&a.Utc==start,"Codex sees a verified main turn absent from the thread index");
                var track=new WorkTrack();
                track.Observe(a,0,start,true);

                sql("INSERT INTO desk.threads VALUES ('b','vscode',0,NULL,@t+1)");
                sql("INSERT INTO thread_turns VALUES ('b','b1',1,'b1','u','inProgress',@t+1,NULL)");
                sql("INSERT INTO thread_items VALUES ('b','b1',1,'u','userMessage',(@t+1)*1000)");
                sql(@"WITH RECURSIVE n(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<33)
                     INSERT INTO desk.threads SELECT 'recent'||x,'cli',0,NULL,@t+2 FROM n");
                var both=at(2);
                track.Observe(both,2,start.AddSeconds(2),true);
                require(both.State==JobState.Running&&both.Key==a.Key&&both.Utc==start.AddSeconds(1),
                    "Codex keeps one shift when a second indexed thread outside the newest 32 joins");
                sql("UPDATE thread_turns SET status='completed',completed_at=@t+3 WHERE thread_id='a'");
                var b=at(3);
                track.Observe(b,3,start.AddSeconds(3),true);
                require(b.State==JobState.Running&&b.Key==a.Key&&track.Began==0&&track.Events==0,
                    "Codex stays busy without restarting the animation when one parallel thread ends");
                sql("UPDATE thread_turns SET status='completed',completed_at=@t+4 WHERE thread_id='b'");
                track.Observe(at(4),4,start.AddSeconds(4),true);
                track.Observe(at(5),5,start.AddSeconds(5),true);
                require(track.Acting(5)==JobState.Done&&track.Events==1&&track.Acting(11)==JobState.Unknown,
                    "Codex celebrates once after the last overlapping main turn completes");
                sql("INSERT INTO thread_turns VALUES ('b','b2',2,'b2','u','inProgress',@t+6,NULL)");
                var fresh=at(6);
                require(fresh.State==JobState.Running&&fresh.Key!=a.Key,"Codex starts a new shift after a gap");
                sql("UPDATE thread_turns SET status='completed',completed_at=@t+7 WHERE turn_id='b2'");
                sql("INSERT INTO thread_turns VALUES ('a','a2',2,'a2','v','inProgress',@t+7,NULL)");
                sql("INSERT INTO thread_items VALUES ('a','a2',2,'v','userMessage',(@t+7)*1000)");
                var swapped=at(7);
                require(swapped.State==JobState.Running&&swapped.Key!=fresh.Key,"non-overlapping tasks do not share a meal timer");
                sql("INSERT INTO thread_turns VALUES ('a','helper',3,'a2',NULL,'completed',@t+7,@t+8)");
                sql("INSERT INTO thread_turns VALUES ('b','b3',3,'b3','u','inProgress',@t+8,NULL)");
                at(8);
                sql("UPDATE thread_turns SET status='completed',completed_at=@t+9 WHERE turn_id='b3'");
                var older=at(9);
                require(older.State==JobState.Running&&older.Key==swapped.Key&&older.Utc==start.AddSeconds(7),
                    "an older active root survives both a child result and the newer conversation finishing");
                sql("UPDATE thread_turns SET status='completed',completed_at=@t+10 WHERE turn_id='a2'");
                sql("INSERT INTO thread_turns VALUES ('missing','m',1,'m','wrong','inProgress',@t+11,NULL)");
                sql("INSERT INTO thread_items VALUES ('missing','m',1,'u','userMessage',(@t+11)*1000)");
                require(at(11).State==JobState.Done,"an unrelated user item cannot certify an unindexed turn");
            }finally{if(db!=IntPtr.Zero)sqlite3_close_v2(db);}
        }
    }
}
