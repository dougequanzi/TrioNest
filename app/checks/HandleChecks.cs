using System;
using System.Diagnostics;
using System.Drawing;
using System.Collections.Generic;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        // Only used by the isolated stress run. Never force collection in normal use.
        int[] HandlePoint(string label,bool collect){
            if(timer.Enabled)throw new InvalidOperationException("handle samples cannot re-enter the suite");
            Application.DoEvents();
            if(collect){
                GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
                Application.DoEvents();
            }
            using(var process=Process.GetCurrentProcess()){
                var usage=new ParlorUsage(process);
                var totals=new[]{usage.Gdi,usage.User,process.HandleCount};
                report.AppendLine("INFO  handles "+label+" GDI/USER/process="+string.Join("/",totals));
                return totals;
            }
        }
        void HandleBatch(string name,Action cycle,int count){
            for(int i=0;i<3;i++)cycle();
            int[] baseline=HandlePoint(name+" warm",true);
            for(int i=0;i<count;i++){
                cycle();
                if(i%4==3)Application.DoEvents();
            }
            HandlePoint(name+" x"+count,false);
            int[] after=HandlePoint(name+" settled",true);
            Require(after[0]-baseline[0]<=5&&after[1]-baseline[1]<=5&&after[2]-baseline[2]<=15,
                name+" resources settle after "+count+" cycles");
        }
        void CheckHandles(){
            if(!testing)throw new InvalidOperationException();
            bool running=timer.Enabled;timer.Stop();
            try{
                CareFixture();EndHover();
                HandlePoint("start",true);
                HandleBatch("menus",delegate{
                    BuildMenu();
                    // Create the same native dropdown handles as expanding submenus without taking focus.
                    foreach(ToolStripItem item in menu.Items){
                        var m=item as ToolStripMenuItem;
                        if(m!=null&&m.HasDropDownItems)GC.KeepAlive(m.DropDown.Handle);
                    }
                },80);
                HandleBatch("picker",delegate{
                    using(var window=new WatchPicker(art,null,new[]{true,true,true},
                        new List<WatchChoice>{new WatchChoice(null,"示例窗口",new Rectangle(20,20,800,600))})){
                        window.TopLevel=false;window.Show();window.Refresh();window.Close();
                    }
                },20);
                HandleBatch("observer",delegate{OpenWatchPanel();watchPanel.Refresh();watchPanel.Close();},20);
                HandleBatch("routes",delegate{OpenRoutes();routes.Refresh();routes.Close();},20);
                HandleBatch("board",delegate{OpenBoard();board.Refresh();board.Close();},20);
                HandleBatch("journal",delegate{Notebook();journal.Refresh();journal.Close();},16);
                HandleBatch("ledger",delegate{OpenBook();book.Refresh();book.Close();},16);
                HandleBatch("gallery",delegate{OpenGallery();gallery.Refresh();gallery.Close();},16);
                HandleBatch("tray",delegate{using(var markerIcon=MarkWatch(true)){}using(var pauseIcon=MarkWatch(false)){}},80);
                HandlePoint("end",true);
            }finally{if(running)timer.Start();}
        }
    }
}
