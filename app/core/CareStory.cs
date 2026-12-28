using System;
using System.Drawing;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        CareStudio studio;
        bool restoreStudio;
        string CareCaption(){
            if(!Caring)return "";
            var a=Art.Names[players[0].Id];var b=Art.Names[players[1].Id];
            if(scene=="delivery")return a+"正在给"+b+"送饭";
            if(scene=="peek")return a+"正在陪"+b+"加班";
            if(scene=="relay")return a+"正在把值班星交给"+b;
            return b+"收工了，正在和"+a+"一起传星星";
        }
        void OpenStudio(){
            EndHover();
            if(studio==null||studio.IsDisposed){
                studio=new CareStudio(art);
                var a=Screen.FromPoint(Cursor.Position).WorkingArea;
                studio.Location=new Point(a.Left+Math.Max(0,(a.Width-studio.Width)/2),a.Top+Math.Max(0,(a.Height-studio.Height)/2));
                studio.Icon=icon;studio.TopMost=true;
            }
            if(!studio.Visible)studio.Show();
            studio.Activate();
        }
        // Only names, actions and local times go in the journal. No source or task data.
        static readonly string[][] careLines={
            new[]{"本龙多盛了一碗，给你。","先吃两口吧，饭还热着呢。","饭放这儿，尾巴不许扫掉喵。"},
            new[]{"只吃一口……再来一口。","这次换你给我留饭啦。","好香，胡须都翘起来了。"},
            new[]{"小蓝云说，它想看看。","忙了好一会儿，我陪你坐坐。","敲这么久，键盘会痒吗？"},
            new[]{"爪子借我暖一下？","旁边给你腾了个位子。","只许看，不许按喵。"},
            new[]{"本龙收工，值班星交给你。","星星放这儿，我去温饭。","接住喵，今晚你看星星。"},
            new[]{"收到，本龙盯着呢。","星星我收好啦，放心去歇吧。","收到，换我守着喵。"},
            new[]{"收工了？接本龙一招！","忙完啦？来接一颗星星。","收工喵！来，接住！"},
            new[]{"哼，这球可难不倒我。","接住啦，再传给你！","再来一轮嘛，就一轮！"}
        };
        internal static string CareWords(string kind,int id,bool reply){
            int row=kind=="delivery"?0:kind=="peek"?2:kind=="relay"?4:6;
            return careLines[row+(reply?1:0)][id];
        }
        static string LifeMoment(string kind,string who,bool lead){
            switch(kind){
                case "delivery":return lead?"给忙着的"+who+"送了碗饭":"吃了"+who+"送来的热饭";
                case "peek":return lead?"在"+who+"身边陪她加班":"加班时"+who+"来陪我了";
                case "relay":return lead?"把值班星交给了"+who:"从"+who+"手里接过值班星";
                default:return lead?"等"+who+"收工后一起传星星":"收工后和"+who+"玩了传星星";
            }
        }
        void FinishCare(){
            if(!CareValid()){CancelScene();return;}
            var day=LocalDay.ToString("MM/dd HH:mm")+"  ";
            for(int i=0;i<2;i++){
                var p=players[i];
                p.Life.Reward(scene=="delivery"?(i==0?"bring":"receive"):scene=="after"?"star":scene);
                p.Pref.Remember(day+LifeMoment(scene,Art.Names[players[1-i].Id],i==0));
            }
            CancelScene();Save();
        }
    }
}
