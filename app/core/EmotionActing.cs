using System;

namespace Nest {
    internal static partial class EmotionEngine {
        static void Act(EmotionView v,string action,string pose,string classic,string reason){
            v.Action=action;v.Pose=pose;v.Classic=classic;v.Reason=reason;
        }
        static void Look(EmotionView v,int focus){
            v.Focus=focus;
            v.Gaze=focus==0?"画面":focus==4?"自己的事":focus==5?"休息":who[focus-1];
        }
        static bool ToRight(EmotionPlan plan,int id,int target){
            return Array.IndexOf(plan.Order,target)>Array.IndexOf(plan.Order,id);
        }
        static void Glance(EmotionPlan plan,EmotionView v,int id,int target,string reason){
            bool right=ToRight(plan,id,target);
            Look(v,target+1);
            Act(v,right?"向右看":"向左看",right?"look_right":"look_left","confused",reason);
        }
        static void Perform(EmotionPlan plan,Mood m,int id,double t){
            var v=m.View;
            Look(v,plan.Focus[id]);
            if(!v.Present){
                Look(v,4);v.Gaze="场外";v.Pulse=0;v.Stimulus="不再接收本轮信号";
                Act(v,"不在场","idle","idle",plan.Invited[id]?"被拎走后，留在新位置":"这次没有邀请她");return;
            }
            if(plan.Busy[id]||plan.Focus[id]==4){
                Look(v,4);v.Pulse=0;
                if(plan.Busy[id])Act(v,"忙工作","work_1","work_1","有工作在手，继续敲键盘");
                else Act(v,"忙自己的","signature_idle","signature_idle","没有在看画面，也不接收转述");
                return;
            }
            if(plan.Resting(id,t)){
                Look(v,5);v.Pulse=0;
                if(plan.Energy[id]<18&&plan.Focus[id]!=5&&t<1.5)
                    Act(v,"揉揉眼","rub_eyes","drowsy","体力不足，先照顾自己");
                else Act(v,"打盹","doze","drowsy","让她休息，室友不会叫醒她");
            }else if(v.Partner>=0){
                Pair(plan,m,id,t);
            }else if(plan.Focus[id]!=0){
                Observe(plan,m,id,t);
            }else{
                Watch(plan,m,id,t);
            }
            // Only a pose without an embedded cloud may receive one. The renderer
            // additionally verifies the resolved skin, including legacy fallbacks.
            if(id==0&&v.Pose!="hug"&&v.Pose!="signature_idle"){
                v.Cloud="prop_cloud_"+(v.Focus==5?"sleepy":
                    plan.Scene==3&&t>=plan.Interval&&v.Values[Tension]>65?"angry":
                    v.Values[Tension]>35&&t-m.PeakTime<4?"scared":
                    v.Values[Sadness]>14?"tearful":v.Values[Joy]>25||v.Values[Safety]>30?"happy":"curious");
            }
        }
        static void Pair(EmotionPlan plan,Mood m,int id,double t){
            var v=m.View;int partner=v.Partner;
            if(plan.Scene==7){
                Look(v,partner+1);Act(v,"拍手","clap","happy","看到对方投入，跟着一起开心");
                if(v.Hops>0)v.Line="你也看到了呀！";
            }else if(v.Supporting){
                if(ToRight(plan,id,partner)&&t>2.2){
                    Look(v,partner+1);Act(v,"伸手安慰","comfort","happy","室友还没缓过来，给她搭把手");
                }else Glance(plan,v,id,partner,"安静陪一会儿，先收起玩具");
                if(t<3.5)v.Line=id==2?"我坐这儿，好不好？":"不着急，我在这儿。";
            }else{
                if(t<3.5)Glance(plan,v,id,partner,"有室友留下来，紧张在消退");
                else{
                    Look(v,partner+1);
                    Act(v,"松口气","relief","blink","有人陪着，恢复得快一些");
                    if(plan.Scene!=4||plan.Focus[1]!=3||!plan.Available(1,t))
                        v.Line=id==0?"我只是觉得，这边坐着舒服。":"嗯……再看一小下。";
                }
            }
        }
        static void Observe(EmotionPlan plan,Mood m,int id,double t){
            var v=m.View;int other=plan.Focus[id]-1;
            if(other==id||!plan.Available(other,t)||!plan.Near){
                Look(v,4);
                Act(v,"忙自己的","signature_idle","signature_idle",
                    !plan.Present(other,t)?"室友不在场，不追过去":!plan.Near?"隔得远，看不清室友反应":"室友在忙或休息，不打扰");
                return;
            }
            if(v.Hops<0){
                Glance(plan,v,id,other,"只看室友，没直接看见画面");
                if(other==0&&plan.Scene==4)v.Gaze="小蓝云";
            }else if(t>=PairEnd&&v.Values[Interest]>18){
                Look(v,0);
                Act(v,"抬头看","watch_up","sit","好奇地看向现在，不重放刚才的刺激");
            }else{
                string reason=v.Hops==2?"看到室友收手，安静看一会儿":
                    !plan.AllowPair?"只看一眼，这次不合演":
                    plan.Energy[id]<35?"有点困，留在原处":"注意到室友的反应";
                Glance(plan,v,id,other,reason);
                if(other==0&&plan.Scene==4&&t<2)v.Gaze="小蓝云";
                if(plan.Scene==4&&id==1&&v.Hops==2&&t>3.6&&t<4.9)v.Line="我没看见。我在看你呀。";
                if(plan.Scene==7&&t<3){
                    Act(v,"好奇","lean_in","confused","看到室友兴奋，想知道她在看什么");
                }
            }
        }
        static void Watch(EmotionPlan plan,Mood m,int id,double t){
            var v=m.View;var p=Temperament.Cast[id];
            if(plan.Energy[id]<35&&t>=3){
                Act(v,"伸懒腰","stretch","drowsy","体力不够，准备歇一会儿");return;
            }
            if(plan.Scene==0){
                if(t>8&&plan.Fun[id]<65)Act(v,t<9.5?"抱好零食":"吃一颗",t<9.5?"popcorn":"snack","sit","画面平静，陪你吃一点零食");
                else Act(v,"安静仰看","watch_up","sit","画面很稳，不必一直有动作");
                return;
            }
            if(!Shock(plan.Scene)){
                if(v.Engaged&&t<1.4&&plan.Scene==7)Act(v,"指给你看","point","happy","节奏加快，想分享这个瞬间");
                else if(v.Engaged)Act(v,plan.Scene==7?"拍手":"前倾",plan.Scene==7?"clap":"lean_in","happy","兴奋达到 60，低于 45 才退出");
                else if(v.Values[Interest]>45&&t<7*p.Attention)Act(v,"追看","lean_in","confused","持续运动吸引了她的注意");
                else Act(v,"安静仰看","watch_up","sit","兴趣平稳，继续看一会儿");
                return;
            }
            double age=t-m.PeakTime;
            double settle=(plan.Scene==6?6.6:5.2)/p.Recovery;
            if(plan.Scene==6&&age<1.6){
                Act(v,"抱紧","hug","signature_idle","彩排中还有点低落，先抱紧熟悉的东西");
            }else if(age<1.35){
                if(m.Peak>=70)Act(v,"受惊缩肩","startled","confused","外显达到 70，身体先缩了一下");
                else if(m.Peak>=30)Act(v,"抬头观察","lean_in","confused","留意到变化，先看清楚");
                else Act(v,"停一拍","watch_up","blink","外表很镇定，只有小动作");
            }else if(age<settle){
                if(id==2&&m.Peak>=70&&age<2.3)Act(v,"捂眼","cover_eyes","blink","有点紧张，先挡住眼睛");
                else if(id==2&&m.Peak>=70&&v.Values[Interest]>25){
                    Act(v,"偷看","peek","confused","又紧张又好奇，忍不住偷看");v.Line="我就睁一只眼。";
                }else if(v.Values[Sadness]>=15)Act(v,"泪眼","teary","sit","彩排预设的低落还没消退");
                else if(m.Peak>=70)Act(v,"抱紧","hug","signature_idle","抱紧熟悉的东西，慢慢缓过来");
                else Act(v,"稳住","watch_up","sit","不急着挪开视线，等变化过去");
            }else if(age<settle+1.8){
                Act(v,"松口气","relief","blink","警觉还在，先松口气");
            }else{
                Act(v,"安静仰看","watch_up","sit",plan.Scene==3?"连续变化已适应，不重复起跳":"视线回到画面，慢慢平静");
            }
        }
    }
}
