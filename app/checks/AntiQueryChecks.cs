using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Nest {
    internal sealed partial class Room {
        void CheckAntiQueries(){AntiActivity.CheckQueries(Require);}
    }
    internal sealed partial class AntiActivity {
        internal static void CheckQueries(Action<bool,string> require){
            IntPtr db=IntPtr.Zero;
            try{
                if(sqlite3_open_v2(Encoding.UTF8.GetBytes(":memory:\0"),out db,6,IntPtr.Zero)!=0)
                    throw new InvalidDataException();
                Action<string> sql=q=>Rows(db,q,null);
                sql(@"CREATE TABLE conversation_summaries(conversation_id TEXT,status TEXT,last_modified_time TEXT,
                    step_count INT DEFAULT 10,last_user_input_step_index INT DEFAULT 4,
                    not_fully_idle INT DEFAULT 0,parent_conversation_id TEXT DEFAULT '',
                    nesting_depth INT DEFAULT 0,killed INT DEFAULT 0)");
                sql(@"WITH RECURSIVE n(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<36)
                    INSERT INTO conversation_summaries(conversation_id,status,last_modified_time)
                    SELECT printf('00000000-0000-0000-0000-%012d',x),
                      CASE WHEN x=1 THEN 'CASCADE_RUN_STATUS_RUNNING' ELSE 'CASCADE_RUN_STATUS_IDLE' END,
                      datetime('now',printf('-%d seconds',40-x)) FROM n");
                sql("UPDATE conversation_summaries SET killed=1 WHERE rowid=34");
                sql("UPDATE conversation_summaries SET parent_conversation_id='parent',nesting_depth=1 WHERE rowid=35");
                var reader=new AntiActivity();
                int logs=0;
                Func<Summary,Step> latest=r=>{
                    logs++;return new Step{Index=9,Type="PLANNER_RESPONSE",Status="DONE"};
                };
                var desktop=Query(db,"",false);
                var now=DateTime.UtcNow;
                var a=reader.Sample(cli=>cli?null:desktop,latest,now);
                require(desktop.Count==34&&a.State==JobState.Running&&logs==1,
                    "AG older desktop job survives 33 newer idle roots without reading their logs");
                sql("UPDATE conversation_summaries SET rowid=101 WHERE rowid=1");
                desktop=Query(db,"",false);
                require(reader.Sample(cli=>cli?null:desktop,latest,now).Key==a.Key,
                    "AG rewriting rowids does not restart a conversation");
                sql("ALTER TABLE conversation_summaries ADD COLUMN has_waiting_steps INT DEFAULT 0");
                sql("ALTER TABLE conversation_summaries ADD COLUMN non_top_level INT DEFAULT 0");
                sql("ALTER TABLE conversation_summaries ADD COLUMN spawner_conversation_id TEXT DEFAULT ''");
                sql("UPDATE conversation_summaries SET non_top_level=1 WHERE rowid=101");
                sql("UPDATE conversation_summaries SET spawner_conversation_id='parent',has_waiting_steps=1 WHERE rowid=3");
                sql("UPDATE conversation_summaries SET status='CASCADE_RUN_STATUS_BUSY' WHERE rowid=2");
                Func<WorkSignal> sample=()=>reader.Sample(cli=>cli?Query(db,"",true):desktop,latest,now);
                var both=sample();
                require(both.State==JobState.Running&&both.Key==a.Key&&both.Via=="AG 命令行",
                    "AG desktop and CLI overlap; spawned and non-top-level CLI rows are ignored");
                foreach(var d in desktop)d.Status="CASCADE_RUN_STATUS_IDLE";
                var b=sample();
                require(b.State==JobState.Running&&b.Key==a.Key,
                    "AG no early celebration or shift restart when desktop finishes before CLI");
                sql(@"INSERT INTO conversation_summaries(rowid,conversation_id,status,last_modified_time)
                      VALUES(102,'invalid','CASCADE_RUN_STATUS_RUNNING',datetime('now')),
                        (103,'00000000-0000-0000-0000-000000000103','CASCADE_RUN_STATUS_BUSY','bad-time')");
                require(sample().State==JobState.Running,"AG malformed siblings do not hide healthy busy rows");
                sql("UPDATE conversation_summaries SET has_waiting_steps=1 WHERE rowid=4");
                require(sample().State==JobState.Waiting,"AG explicit pending steps outrank concurrent jobs");
                sql("UPDATE conversation_summaries SET has_waiting_steps=0");
                require(sample().State==JobState.Running,"AG returns to the remaining active job");
                require(reader.Sample(cli=>cli?null:desktop,latest,now).State==JobState.Unknown,
                    "AG disappearance of a recently active CLI database cannot confirm a finish");
                Func<bool,List<Summary>> partial=cli=>{if(cli)throw new IOException();return desktop;};
                require(reader.Sample(partial,latest,now).State==JobState.Unknown,
                    "AG one unreadable source cannot cause a false all-clear");
                sql("UPDATE conversation_summaries SET status='CASCADE_RUN_STATUS_IDLE' WHERE rowid=2");
                require(sample().State==JobState.Unknown,"AG incomplete metadata cannot establish a terminal result");
                sql("UPDATE conversation_summaries SET non_top_level=1 WHERE rowid IN (102,103)");
                sql("UPDATE conversation_summaries SET status='CASCADE_RUN_STATUS_BUSY' WHERE rowid=2");
                sample();
                sql("UPDATE conversation_summaries SET non_top_level=1 WHERE rowid=2");
                require(sample().State==JobState.Unknown,"AG losing just the active row cannot promote a peer completion");
                require(reader.Sample(cli=>cli?Query(db,"",true):desktop,latest,now.AddMinutes(46)).State==JobState.Done,
                    "AG missing row expiry is based on its last real update");
                sql("UPDATE conversation_summaries SET non_top_level=0,status='CASCADE_RUN_STATUS_IDLE',not_fully_idle=1 WHERE rowid=2");
                require(sample().State==JobState.Unknown,"AG not-fully-idle older work blocks a newer completion");
                sql("UPDATE conversation_summaries SET not_fully_idle=0");
                logs=0;
                require(sample().State==JobState.Done&&logs==2,
                    "AG checks the previously busy row and newest terminal only");
                logs=0;
                require(sample().State==JobState.Done&&logs==1,"AG skips settled sibling logs on subsequent polls");
                sql("UPDATE conversation_summaries SET status='CASCADE_RUN_STATUS_RUNNING' WHERE rowid=2");
                sample();
                sql("UPDATE conversation_summaries SET status='CASCADE_RUN_STATUS_IDLE' WHERE rowid=2");
                var delayed=reader.Sample(cli=>cli?Query(db,"",true):desktop,
                    r=>r.Id.EndsWith("002")?null:latest(r),now);
                require(delayed.State==JobState.Unknown&&sample().State==JobState.Done,
                    "AG a delayed last step in an older active chat defers completion until confirmed");
            }finally{if(db!=IntPtr.Zero)sqlite3_close_v2(db);}
        }
    }
}
