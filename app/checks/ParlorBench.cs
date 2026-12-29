using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        // Run only from --test --parlor-bench. Exercise UpdateLayeredWindow on
        // the test process's own click-through window, never a live profile.
        void CheckParlorBench(){
            if(!testing)throw new InvalidOperationException("Parlor measurements require an isolated test profile");
            Require(!folding&&!BoardOpen&&!state.ParlorOpen,"parlor bench starts with the villa collapsed");
            var original=door;
            var work=houseArea;
            var dpi=houseScale;
            var motion=testMotion;
            bool ghost=state.Ghost,running=timer.Enabled;
            timer.Stop(); // Application.DoEvents must not re-enter Check().
            try{
                CareFixture();MoveGroup(true);
                state.Ghost=house.Ghost=true;
                testMotion=true;
                measuringRoom=true;
                // The animated HWND is real but entirely outside the virtual desktop.
                var screen=SystemInformation.VirtualScreen;
                houseArea=new Rectangle(screen.Left-2048,screen.Top,1920,1080);
                houseScale=2f;
                door=new Rectangle(houseArea.Right-220,houseArea.Top+44,176,176);
                foreach(var p in pets)p.Start("sit",now,120);
                house.ClearEffects();DrawHouse();
                Require(house.Visible&&house.Ghost&&house.IsHandleCreated&&
                    (GetWindowLong(house.Handle,-20)&0x80020)==0x80020,
                    "bench uses a real transparent layered window with input passthrough");
                MeasureParlorFold(true);
                Require(house.DesktopSurface.Size==new Size(1120,760)&&house.ParlorBytes>0,
                    "200 percent parlor opens at 1120 x 760 with scaled layers");
                MeasureParlorIdle();
                MeasureParlorFold(false);
                Require(house.ParlorBytes==0&&house.DesktopSurface==door,
                    "closing restores the villa bounds and releases scaled parlor layers");
                MeasureParlorRelease();
            }finally{
                try{
                    measuringRoom=false;testMotion=false;
                    if(folding){now+=2;DrawHouse();}
                    if(state.ParlorOpen)StartFold(false);
                    door=original;houseScale=dpi;houseArea=work;
                    state.Ghost=house.Ghost=ghost;
                    MoveGroup(false);Fresh();Draw();
                }finally{
                    testMotion=motion;
                    if(running)timer.Start();
                }
            }
        }

        void MeasureParlorFold(bool open){
            var direction=open?"open":"close";
            var submitted=house.Submissions;
            var composed=house.ParlorCompositions;
            double origin=now,first=-1,last=-1,minimum=double.MaxValue,maximum=0;
            int samples=0;
            using(var process=Process.GetCurrentProcess()){
                var cpu=process.TotalProcessorTime;
                var elapsed=Stopwatch.StartNew();
                StartFold(open);
                var previous=submitted;
                do{
                    if(house.Submissions!=previous){
                        // Record completion times, including a synchronous first frame.
                        double ms=elapsed.Elapsed.TotalMilliseconds;
                        if(samples==0)first=ms;
                        else{
                            minimum=Math.Min(minimum,ms-last);
                            maximum=Math.Max(maximum,ms-last);
                        }
                        samples++;last=ms;previous=house.Submissions;
                    }
                    if(!folding||elapsed.Elapsed.TotalSeconds>5)break;
                    Application.DoEvents();
                    Thread.Sleep(1);
                    now=origin+elapsed.Elapsed.TotalSeconds;
                    DrawHouse();
                }while(true);
                elapsed.Stop();
                var used=process.TotalProcessorTime-cpu;
                int frames=house.Submissions-submitted;
                report.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "INFO  parlor 200% {0}: {1:F1} ms wall, {2:F1} ms process CPU, {3} submissions, "+
                    "{4} compositions, completion gaps min/mean/max {5:F1}/{6:F1}/{7:F1} ms, {8} cached bytes",
                    direction,elapsed.Elapsed.TotalMilliseconds,used.TotalMilliseconds,frames,
                    house.ParlorCompositions-composed,samples>1?minimum:0,samples>1?(last-first)/(samples-1):0,
                    maximum,house.ParlorBytes));
                // Slow machines may skip frames. Allow the two boundary presentations.
                Require(!folding&&state.ParlorOpen==open&&samples>=2&&
                    minimum>=33&&frames<=2+Math.Ceiling(30*elapsed.Elapsed.TotalSeconds),
                    "time-driven parlor "+direction+" completes with bounded submissions");
            }
        }

        void MeasureParlorIdle(){
            var submitted=house.Submissions;
            var composed=house.ParlorCompositions;
            double origin=now;
            int calls=0;
            using(var process=Process.GetCurrentProcess()){
                var cpu=process.TotalProcessorTime;
                var elapsed=Stopwatch.StartNew();
                do{
                    Application.DoEvents();
                    Thread.Sleep(40);
                    now=origin+elapsed.Elapsed.TotalSeconds;
                    DrawHouse();calls++;
                }while(elapsed.Elapsed.TotalSeconds<60);
                elapsed.Stop();
                report.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "INFO  parlor 200% static: {0:F2} s wall, {1:F1} ms process CPU, {2} draw calls, "+
                    "{3} submissions, {4} compositions, {5} cached bytes",
                    elapsed.Elapsed.TotalSeconds,(process.TotalProcessorTime-cpu).TotalMilliseconds,calls,
                    house.Submissions-submitted,house.ParlorCompositions-composed,house.ParlorBytes));
                Require(calls>=300&&house.Visible&&state.ParlorOpen&&house.Submissions==submitted&&
                    house.ParlorCompositions==composed,"60 real seconds of fixed content need no repaint or submission");
                pets[1].Start("eat",now,4);
                DrawHouse();
                Require(house.Submissions==submitted+1&&house.ParlorCompositions==composed+1,
                    "a changed indoor pose refreshes the idle surface exactly once");
            }
        }

        struct ParlorUsage {
            [DllImport("user32.dll",EntryPoint="GetGuiResources")]
            static extern int CountObjects(IntPtr process,int type);
            internal readonly int Gdi,User;
            internal readonly long Private;
            internal ParlorUsage(Process process){
                process.Refresh();
                Gdi=CountObjects(process.Handle,0);
                User=CountObjects(process.Handle,1);
                Private=process.PrivateMemorySize64;
                if(Gdi<=0||User<=0||Private<=0)
                    throw new InvalidOperationException("Cannot sample the isolated parlor process");
            }
        }

        // Use a separate click-through HWND in this test process. Drive the
        // actual layer transitions without 100 delays, profile writes or timers.
        void MeasureParlorRelease(){
            const int rounds=100;
            var spec=parlorSpec;
            var pin=new Rectangle(houseArea.Left+210,houseArea.Top+110,88,88);
            var normal=new ParlorLayout(pin,houseArea,1f,spec.Threshold);
            var compact=new ParlorLayout(pin,new Rectangle(houseArea.Location,new Size(320,230)),1f,spec.Threshold);
            var fixture=new RoomPicture();
            for(int i=0;i<3;i++)Array.Copy(spec.Seats[i],fixture.Seats[i],3);
            var poses=new[]{"work_1","eat_1","sit"};
            using(var probe=new HouseLayer{Ghost=true})
            using(var process=Process.GetCurrentProcess()){
                IntPtr hwnd=probe.Handle;
                var desktop=SystemInformation.VirtualScreen;
                Require(!desktop.IntersectsWith(normal.Bounds)&&!desktop.IntersectsWith(compact.Bounds)&&
                    !desktop.IntersectsWith(pin)&&normal.Bounds.Size!=compact.Bounds.Size&&
                    (GetWindowLong(hwnd,-20)&0x80020)==0x80020,
                    "repeated parlor release uses two offscreen sizes and one transparent HWND");
                // Warm each size and its sprites before sampling resource growth.
                ParlorCycle(probe,pin,normal,fixture,poses,hwnd,-1);
                ParlorCycle(probe,pin,compact,fixture,poses,hwnd,0);
                Application.DoEvents();
                int frames=probe.Submissions,composed=probe.ParlorCompositions;
                var before=new ParlorUsage(process);
                var cpu=process.TotalProcessorTime;
                var elapsed=Stopwatch.StartNew();
                for(int n=1;n<=rounds;n++){
                    ParlorCycle(probe,pin,n%2==1?normal:compact,fixture,poses,hwnd,n);
                    if(n%5==0)Application.DoEvents();
                }
                elapsed.Stop();
                var used=process.TotalProcessorTime-cpu;
                var after=new ParlorUsage(process);
                report.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "INFO  parlor {0} offscreen release cycles: {1:F1} ms wall, {2:F1} ms process CPU, "+
                    "GDI {3} -> {4}, USER {5} -> {6}, private MiB {7:F2} -> {8:F2}, "+
                    "{9} submissions, {10} compositions, {11} final cached bytes",
                    rounds,elapsed.Elapsed.TotalMilliseconds,used.TotalMilliseconds,before.Gdi,after.Gdi,
                    before.User,after.User,before.Private/1048576.0,after.Private/1048576.0,
                    probe.Submissions-frames,probe.ParlorCompositions-composed,probe.ParlorBytes));
                Require(probe.Submissions-frames==3*rounds&&probe.ParlorCompositions-composed==2*rounds,
                    "100 cycles present entry, steady room and villa once each with no redundant idle submission");
                // A short burst cannot establish the 24-hour private-memory trend.
                // Retained per-cycle native objects would exceed the project limits.
                Require(after.Gdi-before.Gdi<=20&&after.User-before.User<=20,
                    "100 parlor releases keep GDI and USER growth within 20 objects each");
            }
        }

        void ParlorCycle(HouseLayer layer,Rectangle pin,ParlorLayout room,RoomPicture fixture,
                         string[] poses,IntPtr hwnd,int cycle){
            layer.PrepareRoom(parlorSpec,room,pin.Width);
            layer.PaintRoom(art,poses,room,false,.53,false,fixture);
            layer.PaintRoom(art,poses,room,false,.65,false,fixture);
            layer.PaintRoom(art,poses,room,false,.65,false,fixture);
            if(!layer.Visible||!layer.LooksInside||layer.DesktopSurface!=room.Bounds||
               layer.ParlorBytes<4L*room.Bounds.Width*room.Bounds.Height)
                throw new InvalidOperationException("Parlor surface missing at cycle "+cycle);
            layer.UnloadRoom();
            layer.PaintHouse(pin,0);
            if(layer.LooksInside||layer.ParlorBytes!=0||layer.DesktopSurface!=pin)
                throw new InvalidOperationException("Collapsed villa retained room data at cycle "+cycle);
            layer.SuspendHouse();
            if(layer.Visible||!layer.IsHandleCreated||layer.Handle!=hwnd||!layer.DesktopSurface.Size.IsEmpty||
               layer.ParlorBytes!=0)
                throw new InvalidOperationException("Suspended layer did not release its surface at cycle "+cycle);
        }
    }
}
