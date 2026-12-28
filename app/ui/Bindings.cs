using System;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        static readonly WorkSignal Offline=WorkSignal.Unknown("离线生活");
        int SourceOf(int actor){return state.Sources[actor];}
        void ResetActor(int actor){
            int source=SourceOf(actor);
            if(source>=0)jobs.Rebase(source);
            shifts[actor].Reset();tracks[actor].Reset();
            pets[actor].OnDuty=JobState.Unknown;
        }
        void BindSource(int actor,int source){
            int old=SourceOf(actor);
            if(old==source)return;
            int peer=source<0?-1:Array.IndexOf(state.Sources,source);
            EndHover();SilenceWork();
            if(Caring)CancelScene();
            // Keep unrelated work clocks running. Invalidate pending samples before swapping.
            ResetActor(actor);
            if(peer>=0){
                ResetActor(peer);
                state.Sources[peer]=old;
            }else if(old>=0)quotas.Forget(old);
            state.Sources[actor]=source;
            nextActivity=0;
            if(book!=null&&!book.IsDisposed)book.Pulse(true);
            Draw();Save(true);
        }
        void AddBindings(ToolStripItemCollection parent){
            var list=Item(parent,"数据源绑定",null).DropDownItems;
            for(int i=0;i<pets.Length;i++){
                int actor=i,old=SourceOf(i);
                string name=old<0?"离线生活":QuotaText.Services[old];
                var choices=Item(list,Art.Names[i]+"   /   "+name,null).DropDownItems;
                for(int k=0;k<QuotaText.Services.Length;k++){
                    int source=k,peer=Array.IndexOf(state.Sources,k);
                    string label=QuotaText.Services[k];
                    if(peer>=0&&peer!=actor)label+="   /   与"+Art.Names[peer]+"交换";
                    Item(choices,label,()=>BindSource(actor,source),old==source);
                }
                choices.Add(new ToolStripSeparator());
                Item(choices,"离线生活",()=>BindSource(actor,-1),old<0);
            }
        }
    }
}
