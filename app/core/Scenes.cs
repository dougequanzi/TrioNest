using System;
using System.Linq;
using System.Drawing;
using System.Collections.Generic;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        // A line keeps the speaker, readable text and optional silent reactions together.
        sealed class Line {
            internal readonly int Who;
            internal readonly string Words,Sticker;
            internal readonly string[] Poses={"idle","idle","idle"};
            internal Line(string text){
                if(text.Length<2||text[0]<'0'||text[0]>'2')throw new FormatException("缺少说话人或台词");
                string[] parts=text.Split('@');
                Who=parts[0][0]-'0';Words=parts[0].Substring(1);
                if(string.IsNullOrWhiteSpace(Words)||Words.Length>64||Words.Any(char.IsControl)||parts.Length>2)
                    throw new FormatException("无效台词 "+text);
                Poses[Who]="talk";
                if(parts.Length==1)return;
                foreach(string cue in parts[1].Split(',')){
                    if(Sticker==null&&Art.PropKeys.Contains(cue)){Sticker=cue;continue;}
                    var fields=cue.Split(':');
                    int actor;
                    if(fields.Length!=2||!int.TryParse(fields[0],out actor)||actor<0||actor>=Poses.Length||
                       Poses[actor]!="idle"||!new[]{"happy","confused","pout_shy","laugh_big"}.Contains(fields[1]))
                        throw new FormatException("无效听众表情 "+text);
                    Poses[actor]=fields[1];
                }
            }
        }
        readonly Line[][] scripts,cheers;
        static Line[][] ParseStories(string text){
            var rows=text.Split(new[]{'\n','\r'},StringSplitOptions.RemoveEmptyEntries)
                .Select(s=>s.Trim()).Where(s=>s.Length!=0).ToArray();
            if(rows.Length==0||rows.Length>256)throw new FormatException("剧本数量无效");
            return rows.Select(s=>{
                if(s.Length>512)throw new FormatException("单段剧本过长");
                var lines=s.Split('|').Select(t=>new Line(t.Trim())).ToArray();
                if(lines.Length!=3||lines.Select(t=>t.Who).Distinct().Count()!=3)
                    throw new FormatException("每段应有三位不同的说话人");
                return lines;
            }).ToArray();
        }
        static Line[][] Stories(string res,CustomContent pack){
            string text=pack.Text(res+".txt");
            if(!string.IsNullOrEmpty(text)){
                try{
                    bool append=text.StartsWith("+\n",StringComparison.Ordinal)||text.StartsWith("+\r",StringComparison.Ordinal);
                    var extra=ParseStories(append?text.Substring(1):text);
                    return append?ParseStories(Art.Read(res)).Concat(extra).ToArray():extra;
                }catch(FormatException){} // Ignore an incomplete or malformed optional file.
            }
            return ParseStories(Art.Read(res));
        }
        readonly Queue<int> unread=new Queue<int>();
        static readonly string[][] patWords={
            new[]{"本龙只是刚好路过。","小蓝云也要摸一下。","今天准你多摸两下。"},
            new[]{"晚饭想吃什么呀？","给你留了好吃的！","这次我也有好好休息哦。"},
            new[]{"耳朵会痒啦！","送你一颗星星喵。","下回换我摸你！"}};
        static readonly string[] nightWords={"这边凉快……晚安。","明天见，记得早点睡哦。","最后一颗星，分给你喵。"};
        string scene;
        Line[] lines;
        static readonly string[] puzzled={"嗯？龙角上沾了什么？","是我脸上有饭粒吗？","你是不是藏了逗猫棒？"};
        static readonly string[] shy={"本龙才没有脸红！","等、等我把这口咽下去。","耳朵都要被你揉热啦。"};
        static readonly string[] amused={"哈哈，小蓝云也在挠我！","哈哈哈，勺子都拿不稳了！","喵哈哈，摸到痒痒肉啦！"};
        string PatLine(Pet p){
            switch(p.Expression){
                case "confused":return puzzled[p.Id];
                case "pout_shy":return shy[p.Id];
                case "laugh_big":return amused[p.Id];
                default:return patWords[p.Id][rng.Next(patWords[p.Id].Length)];
            }
        }
        int speaker=-1,lineIndex,rushIndex;
        double lineEnd,launch;
        List<Pet> players;
        int lastTurn;
        void Say(int id,string words,string sticker=null){
            workVoice=-1;speaker=id;lineEnd=now+2.3+Math.Min(2.5,.11*words.Length);
            balloon.Say(id,words,pets[id].ScaleFactor,sticker);
        }
        void CancelScene(){
            ResetPlay();
            foreach(var b in pets)
                if(b.Act=="pass"||b.Act=="rush"||b.Act=="chat"||b.Act=="duet")b.Stop(now);
            workVoice=-1;speaker=-1;scene=null;players=null;lines=null;
            star.Hide();balloon.Hide();
        }
        void Theatre(bool rush){
            if(Focused||!pets.All(Shown))return;
            CancelScene();
            if(rush)lines=cheers[rushIndex++%cheers.Length];
            else{
                if(unread.Count==0)foreach(int i in Enumerable.Range(0,scripts.Length).OrderBy(x=>rng.Next()))unread.Enqueue(i);
                lines=scripts[unread.Dequeue()];
            }
            scene=rush?"rush":"chat";
            foreach(var p in pets){p.Stop(now);p.Start(scene,now,0);}
            nextAutoChat=now+1200;lineIndex=0;Speak();Draw();
        }
        void Speak(){
            if(lines==null||lineIndex>=lines.Length){CancelScene();return;}
            var line=lines[lineIndex++];
            if(scene=="chat")foreach(var p in pets){
                p.Expression=line.Poses[p.Id];
                p.Began=now;
            }
            Say(line.Who,line.Words,line.Sticker);pets[line.Who].Jump=now;
        }
        void Stars(bool automatic){
            if(Focused)return;
            var candidates=pets.Reverse().Where(p=>Shown(p)&&WillPlay(p)&&(!automatic||CanJoinPlay(p))).ToList();
            if(candidates.Count==0)return;
            var area=(candidates.Contains(pets[current])?pets[current]:candidates[0]).Area;
            candidates.RemoveAll(p=>p.Area!=area);
            BeginPlay("pass",candidates,automatic,false);
        }
        const double Toss=.95;
        int Turns {get{return players.Count==1?2:players.Count*2;}}
        void TickScene(){
            if(speaker>=0&&now>=lineEnd){
                if(Caring){speaker=-1;balloon.Hide();}
                else Speak();
            }
            if(!Playing)return;
            if(!PlayValid()){CancelScene();return;}
            if(Duet){TickDuet();return;}
            double progress=Math.Max(0,(now-launch)/Toss);
            if(progress>=Turns+.78/Toss){FinishPlay();return;}
            int k=Math.Min((int)progress,Turns-1);
            int n=players.Count;
            Pet a=players[k%n],b=players[(k+1)%n];
            int h=a.BodyHeight;
            var area=a.WorkArea;
            pass=new StarToss(k,progress-k,Hand(a),Hand(b),.77f*h,area.Top+.19f*h,n==1?-.20f*h:0);
            foreach(var p in players)p.Expression="idle";
            if(pass.Sending)a.Expression="pass_star";
            if(pass.Receiving)b.Expression="pass_star";
            if(lastTurn!=k&&!pass.Sending&&progress<Turns){lastTurn=k;a.Jump=now;}
        }
        StarToss pass;
        bool HandRight(Pet p){
            if(players==null||players.Count<2)return false;
            // Keep one consistent hand through a three-way catch and return.
            int previous=(players.IndexOf(p)+players.Count-1)%players.Count;
            return StarToss.Right(p.Feet.X,players[previous].Feet.X,p.BodyHeight);
        }
        PointF Hand(Pet p){
            return art.StarHand(p.Id,p.Feet.X,p.Feet.Y,p.BodyHeight,HandRight(p));
        }
        void DrawStar(){
            int h=players[0].BodyHeight;
            var area=players[0].WorkArea;
            float x=Math.Max(area.Left+.13f*h,Math.Min(area.Right-.13f*h,pass.X));
            // The last catch settles in the palm instead of teleporting to the feet.
            float scale=(float)Math.Min(1,(Turns*Toss+.78-(now-launch))/.45);
            int size=(int)(h*.23f*scale);
            if(size<2){star.Hide();return;}
            star.At(art,x,pass.Y,size,pass.Spin);
        }
    }
}
