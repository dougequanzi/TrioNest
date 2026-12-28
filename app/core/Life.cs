using System;

namespace Nest
{
    // One instance per roommate. Only elapsed, simulated time changes needs.
    public sealed class Life
    {
        public double Energy { get; set; }
        public double Food { get; set; }
        public double Fun { get; set; }
        public double Company { get; set; }

        // A reserved night survives restart. An interrupted interaction is never replayed.
        public int LastNight { get; set; }
        // LastNight reserves an attempt, including interrupted and unanswered ones.
        // A new night only earns its journal mark on a successful response.
        public int PatNight { get; set; }
        public bool PattedAfterMidnight { get; set; }
        public string Observations { get; set; }
        public int Stage { get; set; }
        public int Confirmations { get; set; }
        public int Misses { get; set; }

        const int Observe = 0, Trial = 1, Stable = 2, Dormant = 3;
        bool pending;
        DateTime startedNight;
        string previous;

        public Life()
        {
            Energy = 84; Food = 72; Fun = 65; Company = 77;
            Observations = "";
        }

        static double Bound(double n) { return double.IsNaN(n)?50:Math.Max(0, Math.Min(100, n)); }
        internal void Normalize(){
            Energy=Bound(Energy); Food=Bound(Food); Fun=Bound(Fun); Company=Bound(Company);
            if(Observations==null)Observations="";
            if(Observations.Length>7||Observations.Trim('0','1').Length!=0||Stage<0||Stage>3||Confirmations<0||Confirmations>2||Misses<0||Misses>7)Forget();
        }
        internal bool Urgent {get{return Food<12||Energy<12;}}
        internal bool RestNeeded {get{return Energy<30||Food<20;}}

        public void Advance(int id, double seconds, bool sleeping)
        {
            if (seconds <= 0 || double.IsNaN(seconds) || double.IsInfinity(seconds)) return;
            double minutes = seconds / 60;
            Energy = Bound(Energy + minutes * (sleeping ? 34 : (id == 0 ? -4.4 : -3.1)));
            Food = Bound(Food - minutes * (sleeping ? 1 : (id == 0 ? 6 : 4)));
            Fun = Bound(Fun - minutes * (sleeping ? 0 : (id == 2 ? 8 : 4)));
            Company = Bound(Company - minutes * (sleeping ? 0 : (id == 1 ? 5 : 3)));
        }

        static readonly string[] Actions = {"sit", "walk", "work", "eat", "nap", "star", "idle"};

        public string Choose(int id, Random rng, bool friends)
        {
            if (Food < 12) return "eat";
            if (Energy < 12) return "nap";
            bool dragon = id == 0, whale = id == 1, cat = id == 2;
            // Temperament affects choices, never the evidence recorded at bedtime.
            double bored = Math.Max(0, 70 - Fun);
            double lonely = Math.Max(0, 72 - Company);
            double[] weights = {
                (dragon ? 21 : 13) + Math.Max(0, 56 - Energy) * .4,
                (cat ? 19 : 14) + bored * .35,
                (whale ? 24 : 9) * (Energy < 35 ? .25 : 1),
                Math.Max(0, (dragon ? 68 : 57) - Food) * (dragon ? 2.5 : 2),
                Math.Max(0, (dragon ? 58 : 43) - Energy) * 2.5,
                (cat ? 13 : 4) + bored * (cat ? 1.5 : .75) +
                    (friends ? lonely * (whale ? 1.4 : .9) : 0),
                12
            };
            double total = 0;
            for (int i = 0; i < Actions.Length; ++i) {
                if (Actions[i] == previous) weights[i] *= .18;
                total += weights[i];
            }
            double ticket = rng.NextDouble() * total;
            for (int i = 0; i < Actions.Length; ++i)
                if ((ticket -= weights[i]) < 0) return Actions[i];
            return "idle";
        }

        public void Reward(string action)
        {
            previous = action;
            switch (action) {
                case "pat":  Company = Bound(Company + 28); Fun = Bound(Fun + 12); break;
                case "bring": Company=Bound(Company+14); Fun=Bound(Fun+5); break;
                case "receive": Food=Bound(Food+34); Company=Bound(Company+14); break;
                case "peek": Company=Bound(Company+16); Fun=Bound(Fun+7); break;
                case "relay": Company=Bound(Company+12); break;
                case "share": Food = Bound(Food + 38); Company = Bound(Company + 22); break;
                case "read": Energy = Bound(Energy + 7); Company = Bound(Company + 15); Fun = Bound(Fun+8); break;
                case "tease": Fun = Bound(Fun + 24); Company = Bound(Company + 15); break;
                case "light": Company = Bound(Company + 10); break;
                case "star": Company = Bound(Company + 20); Fun = Bound(Fun + 38); break;
                case "eat":  Food = Bound(Food + 58); break;
                case "sit":  Energy = Bound(Energy + 3); break;
                case "walk": Fun = Bound(Fun + 10); break;
                case "work": Fun = Bound(Fun + 5); Energy = Bound(Energy - 2); break;
                case "nap":  Energy = Bound(Energy + 12); break;
            }
        }

        public string Mood()
        {
            if (Food < 30) return "有点饿了";
            if (Energy < 35) return "困得直点头";
            if (Fun < 35) return "想玩一会儿";
            if (Company < 35) return "想找人作伴";
            if (Fun > 80 && Company > 80) return "心情很好";
            return "悠闲自在";
        }

        public bool Waiting { get { return Stage == Trial || Stage == Stable; } }

        static int DateKey(DateTime date){return date.Year*10000+date.Month*100+date.Day;}
        internal bool RecordedNight(DateTime now)
        {
            if(PatNight==0 || PatNight!=LastNight)return false;
            if(now.Hour>=22)return PatNight==DateKey(now);
            if(now.Date==DateTime.MinValue)return false;
            return (now.Hour<3 || PattedAfterMidnight) && PatNight==DateKey(now.AddDays(-1));
        }

        internal bool NightDue(DateTime now)
        {
            if (now.Hour >= 3 && now.Hour < 22) return false;
            if (now.Hour < 3) {
                if (now.Date == DateTime.MinValue) return false;
                now = now.AddDays(-1);
            }
            return DateKey(now) > LastNight;
        }

        public bool BeginNight(DateTime now)
        {
            if(!NightDue(now))return false;
            startedNight=now;
            LastNight=DateKey(now.Hour<3 ? now.AddDays(-1) : now);
            pending = true;
            return true;
        }

        public void CancelNight() { pending = false; }

        int Evidence()
        {
            int n = 0;
            foreach (char c in Observations ?? "") if (c == '1') n++;
            return n;
        }

        public void EndNight(bool patted,DateTime? when=null)
        {
            if (!pending) return;
            pending = false;
            if(patted){
                PatNight=LastNight;
                PattedAfterMidnight=DateKey(when??startedNight)>LastNight;
            }
            if (Stage == Observe) {
                Observations = (Observations ?? "") + (patted ? "1" : "0");
                if (Observations.Length > 7)
                    Observations = Observations.Substring(Observations.Length - 7);
                if (Evidence() >= 3) Stage = Trial;
            } else if (Stage == Dormant) {
                if (patted) { Stage = Trial; Confirmations = Misses = 0; }
            } else if (patted) {
                Misses = 0;
                if (Stage == Trial && ++Confirmations >= 2) Stage = Stable;
            } else if (++Misses >= 7) {
                Stage = Dormant;
                Confirmations = 0;
            }
        }

        public string HabitText()
        {
            if (Stage == Dormant) return "暂时不等了，睡前再摸摸就能唤醒";
            if (Stage == Stable) return "已习惯睡前等摸头 · 试探时回应了两晚";
            if (Stage == Trial) return "试着等摸头 · 已回应 " + Confirmations + "/2 晚";
            return "观察中 · 睡前摸头 " + Evidence() + "/3 晚";
        }

        public void Forget()
        {
            pending = false;
            PatNight=0; PattedAfterMidnight=false;
            Stage = Observe;
            Observations = "";
            Confirmations = Misses = 0;
        }

        static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("Life test: " + message);
        }

        public static void SelfTest()
        {
            var r = new Random(77);
            var l = new Life();
            var n = new DateTime(2026, 12, 31, 22, 0, 0);
            Check(!l.BeginNight(n.AddMinutes(-1)) && !l.BeginNight(n.AddHours(5)), "time limits");
            Check(l.BeginNight(n), "22:00");
            for (int i=0; i<100; ++i) { l.Reward("pat"); l.EndNight(true); }
            Check(!l.BeginNight(n.AddHours(4).AddMinutes(59)) && l.Evidence()==1, "same night");
            Check(l.BeginNight(n.AddDays(1)), "next night");
            l.CancelNight(); l.EndNight(true);
            Check(l.Observations=="1", "cancel");
            for (int i=2; i<=8; ++i) {
                Check(l.BeginNight(n.AddDays(i)), "rolling window");
                l.EndNight(i>=7);
            }
            Check(!l.Waiting && l.Evidence()==2 && l.Observations.Length==7, "outside seven");
            for (int i=9; i<=11; ++i) {
                Check(l.BeginNight(n.AddDays(i)), "trial night");
                l.EndNight(true);
                Check(l.Waiting && l.Confirmations == i-9, "three plus two");
            }
            Check(l.Stage==Stable, "stable");
            for (int i=0; i<7; ++i) {
                Check(l.BeginNight(n.AddDays(110+i)), "skip offline");
                l.EndNight(false);
                Check(l.Waiting == (i<6), "fade");
            }
            Check(l.BeginNight(n.AddDays(117)), "reminder"); l.EndNight(true);
            Check(l.Stage == Trial && l.Confirmations==0, "revive");
            l.Forget();
            Check(!l.Waiting && l.Evidence()==0 && !l.BeginNight(n.AddDays(117)), "forget");
            for (int id=0; id<3; ++id) {
                l = new Life();
                for (int i=0; i<200; ++i) {
                    l.Advance(id, 20, false);
                    string action = l.Choose(id,r,i%2==0);
                    Check(Array.IndexOf(Actions,action)>=0, "known action");
                    l.Reward(action);
                    Check(l.Energy==Bound(l.Energy) && l.Food==Bound(l.Food) &&
                        l.Fun==Bound(l.Fun) && l.Company==Bound(l.Company) && l.Evidence()==0, "simulation");
                }
                l.Advance(id, 3600, false);
                Check(l.Choose(id,r,false)=="eat", "hungry"); l.Reward("eat");
                Check(l.Choose(id,r,false)=="nap", "tired"); l.Advance(id,30,true);
                Check(l.Energy > 0 && l.Mood().Length>0 && l.HabitText().Length>0, "sleep");
            }
        }
    }
}
