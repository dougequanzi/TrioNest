using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class Room {
        HomeBoard board;
        ParlorArt boardArt;
        ParlorLayout boardCanvas;
        readonly string[] boardMoods=new string[3];
        readonly ContextMenuStrip boardMenu=new ContextMenuStrip();
        bool boardPointer,reopenBoard,boardClosing;
        bool BoardOpen {get{return board!=null&&!board.IsDisposed;}}
        bool BoardVisible {get{return BoardOpen&&board.Visible&&board.WindowState!=FormWindowState.Minimized;}}
        void OpenBoard(){
            if(ended)return;
            if(away){reopenBoard=true;return;}
            if(BoardOpen){
                if(board.WindowState==FormWindowState.Minimized)board.WindowState=FormWindowState.Normal;
                if(!board.Visible)board.Show();
                if(!testing){board.BringToFront();board.Activate();}
                DrawBoard();return;
            }
            CancelGrabs();CloseDoorCard();EndHover();house.SuspendHouse();layout=null;
            var form=board=new HomeBoard(art,BoardCommand);
            form.Icon=icon;form.CancelPointer=AbortPointer;
            if(testing)form.Location=new Point(SystemInformation.VirtualScreen.Left-form.Width-200,0);
            form.FormClosed+=delegate{
                if(board!=form)return;
                StopIndoorWait();EndBoardPointer(false);board=null;UnloadBoard();
                if(!ended&&!boardClosing){LocateHouse();Draw();}
            };
            form.MouseDown+=delegate(object sender,MouseEventArgs e){
                if(e.Button==MouseButtons.Left)BoardDown(form.PointToScreen(e.Location));
                else if(e.Button==MouseButtons.Right&&form.RoomBounds.Contains(e.Location))ShowIndoorMenu(current);
            };
            form.MouseMove+=delegate(object sender,MouseEventArgs e){
                if(boardPointer)MoveHouse(form.PointToScreen(e.Location));
            };
            form.MouseUp+=delegate(object sender,MouseEventArgs e){
                if(!boardPointer||e.Button!=MouseButtons.Left)return;
                MoveHouse(form.PointToScreen(e.Location));EndBoardPointer(PointerSafe());
            };
            form.MouseCaptureChanged+=delegate{if(boardPointer&&!form.Capture)EndBoardPointer(false);};
            // A topmost overlay can send WM_ACTIVATE synchronously while
            // creating its handle. Check the actual foreground on the next tick.
            // MouseCaptureChanged handles immediate loss of the pointer.
            form.Resize+=delegate{
                if(boardPointer)EndBoardPointer(false);
                if(form.WindowState==FormWindowState.Minimized){StopIndoorWait();UnloadBoard();}
            };
            form.Show();DrawBoard();
        }
        void UnloadBoard(){
            if(boardArt!=null)boardArt.Dispose();
            boardArt=null;boardCanvas=null;
        }
        void DrawBoard(){
            if(!BoardVisible||away)return;
            if(!roomUnavailable&&boardArt==null){
                try{
                    if(parlorSpec==null)parlorSpec=ParlorSpec.Read(Art.Read("house/parlor.json"));
                    // This artwork cache is independent of client size. Live resize
                    // only rescales the view; it cannot restart an action or decode PNGs.
                    boardCanvas=new ParlorLayout(new Rectangle(700,500,176,176),new Rectangle(0,0,1120,760),2,parlorSpec.Threshold);
                    boardArt=new ParlorArt(parlorSpec,boardCanvas){Embedded=true};
                }catch(Exception e){UnloadBoard();ParlorFailure(e);}
            }
            bool changed=false;
            if(boardArt!=null){
                ReadRoomPicture();boardArt.Picture=picture;
                bool light=house.Target||house.Pulsing(now);
                changed=boardArt.Changed(occupants,light,false);
                if(changed)boardArt.Paint(art,occupants,light,false,.65,boardCanvas,null);
            }
            for(int i=0;i<3;i++)boardMoods[i]=Present(pets[i])?(pets[i].Pref.Inside?InsideMood(pets[i]):Mood(i)):"已隐藏";
            board.UpdateScene(boardArt==null?null:boardArt.Image,state,boardMoods,occupants,LocalDay,changed);
        }
        void BoardDown(Point pt){
            if(!BoardVisible||boardArt==null||grabbed!=null||BusyDoor||!RoomRectangle.Contains(pt))return;
            int id=boardArt.ResidentAt(art,RoomLocal(pt));
            if(id<0){FurniturePress(RoomLocal(pt));return;}
            if(!CarryAllowed(pets[id]))return;
            foregroundAtPress=GetForegroundWindow();RememberDisplays();
            boardDownScale=DisplayDpi.ForWindow(board.Handle);
            pressedPart=id;housePress=pt;houseMoved=false;movingHouse=boardPointer=true;
            board.Capture=true;WakeHouse();
        }
        void EndBoardPointer(bool commit){
            if(!boardPointer)return;
            boardPointer=movingHouse=false;
            if(BoardOpen)board.Capture=false;
            bool click=commit&&!houseMoved;
            if(carried!=null)EndCarry(commit);
            houseMoved=false;
            if(click)FinishPress();else{AbortDoor();DrawHouse();}
        }
        void BoardCommand(string cmd,int id){
            if(ended||!BoardOpen)return;
            if(id>=0&&id<3)current=id;
            if(cmd=="close"){board.Close();return;}
            if(away||BusyDoor||grabbed!=null)return;
            switch(cmd){
                case "journal":Notebook();break;
                case "work":OpenBook();break;
                case "watch":OpenWatchPanel();break;
                case "settings":ShowSettings();break;
                case "gallery":OpenGallery();break;
                case "visit":ShowIndoorMenu(current);break;
                case "all":MoveGroup(SendGroupHome);break;
                case "show":SetVisible(current,true);break;
                case "home":ToggleHome(pets[current]);break;
                case "eat":case "greet":if(Present(pets[current]))Solo(current,cmd);break;
            }
            DrawBoard();
        }
        void ResetBoardMenu(){
            while(boardMenu.Items.Count>0)boardMenu.Items[0].Dispose();
        }
        void ShowSettings(){
            ResetBoardMenu();Preferences(boardMenu.Items);
            Item(boardMenu.Items,"回家的路…",OpenRoutes);
            boardMenu.Show(Cursor.Position);
        }
        void ShowIndoorMenu(int id){
            ResetBoardMenu();IndoorItems(boardMenu.Items,id,"");PopupIndoorMenu();
        }
        void DisposeBoard(){
            boardClosing=true;
            if(BoardOpen)board.Dispose();
            board=null;boardMenu.Dispose();UnloadBoard();
        }
    }
}
