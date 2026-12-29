using System;

namespace Nest {
    // Separate from Profile/Room. All times and interventions are relative to this take.
    internal sealed class EmotionPlan {
        internal static readonly string[] Scenes = {
            "平静","持续运动","突然变化","持续紧张","室友受惊","主动安慰","恢复安心","一起兴奋"
        };
        static readonly int[] normal = {0,2,1}, fishInMiddle = {0,1,2};
        internal int[] Order { get { return Scene==5 ? fishInMiddle : normal; } }
        internal int Scene {get;private set;}
        internal double Length {get{return Scene==3 ? 28 : 12;}}
        internal int Strength, Interval;
        internal bool Near, AllowPair;
        internal readonly bool[] Invited=new bool[3], Busy=new bool[3];
        // 0 screen, 1..3 a roommate, 4 own activity, 5 rest.
        internal readonly int[] Focus=new int[3], Energy=new int[3], Fun=new int[3];
        internal readonly double[] LeaveAt=new double[3];

        internal EmotionPlan(){Reset(4);}
        internal void Reset(int scene){
            if(scene<0||scene>=Scenes.Length)throw new ArgumentOutOfRangeException("scene");
            Scene=scene;Strength=40;Interval=3;Near=AllowPair=true;
            for(int i=0;i<3;i++){
                Invited[i]=true;Busy[i]=false;Focus[i]=0;
                Energy[i]=80;Fun[i]=50;LeaveAt[i]=double.PositiveInfinity;
            }
            switch(scene){
                case 0: Energy[1]=24;break;
                case 1: Energy[1]=14;Fun[2]=20;break;
                case 4: Focus[2]=1;Focus[1]=3;Energy[1]=32;break;
                case 5: Focus[0]=Focus[1]=3;break;
                case 6: Focus[2]=1;Focus[1]=4;break;
                case 7: Focus[0]=3;Focus[1]=1;break;
            }
        }
        internal bool Present(int id,double t){return Invited[id]&&LeaveAt[id]>t;}
        internal bool Resting(int id,double t){
            if(Focus[id]==5||Energy[id]<18)return true;
            return !Busy[id]&&Energy[id]<35&&t>=5;
        }
        internal bool Available(int id,double t){
            return Present(id,t)&&!Busy[id]&&!Resting(id,t)&&Focus[id]!=4;
        }
    }

    internal sealed class EmotionView {
        internal int Focus, Expression, Hops=-1, Partner=-1, Reactions;
        internal bool Present, Engaged, Supporting;
        internal string Gaze, Action, Pose, Classic, Cloud, Line;
        internal string Reason, Stimulus="暂时没有新刺激";
        internal double[] Values;
        internal double Pulse, Received;
    }

    internal sealed class Temperament {
        internal readonly double Curiosity,Motion,Surprise,Show,Social,Care,Share,Recovery,Attention;
        Temperament(int curiosity,int motion,int surprise,int show,int social,int care,int share,int recovery,int attention){
            Curiosity=curiosity*.01;Motion=motion*.01;Surprise=surprise*.01;Show=show*.01;
            Social=social*.01;Care=care*.01;Share=share*.01;Recovery=recovery*.01;Attention=attention*.01;
        }
        internal static readonly Temperament[] Cast={
            new Temperament(85,110,100,45,85,90,60,110,140),
            new Temperament(75,65,110,95,150,150,105,90,100),
            new Temperament(150,150,145,145,110,105,150,130,75)
        };
    }
}
