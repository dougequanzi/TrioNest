using System;
using System.Drawing;
using System.Windows.Forms;

namespace Nest {
    internal sealed partial class EmotionStudio {
        // One logical slider scales with the rest of the canvas when changing monitors.
        sealed class Dial : Control {
            readonly string label, unit;
            readonly int minimum, maximum, width;
            readonly Action<int> changed;
            int value;
            bool sliding;
            internal Dial(string label,int width,int min,int max,string unit,Action<int> changed){
                this.label=label; this.width=width; minimum=min; maximum=max;
                this.unit=unit; this.changed=changed;
                DoubleBuffered=true; TabStop=true; BackColor=Color.White; Cursor=Cursors.Hand;
                AccessibleRole=AccessibleRole.Slider;
            }
            internal void Set(int n){
                value=Math.Max(minimum,Math.Min(n,maximum));
                AccessibleName=label+" "+value+unit; Invalidate();
            }
            void Change(int n){
                int before=value;
                Set(n);
                if(before!=value)changed(value);
            }
            void FromMouse(int x){
                float factor=(x*width/(float)Width-9)/(width-18);
                Change(minimum+(int)Math.Round(factor*(maximum-minimum)));
            }
            protected override void OnMouseDown(MouseEventArgs e){
                base.OnMouseDown(e);
                if(e.Button!=MouseButtons.Left)return;
                Focus(); Capture=true; sliding=true; FromMouse(e.X);
            }
            protected override void OnMouseMove(MouseEventArgs e){
                base.OnMouseMove(e); if(sliding)FromMouse(e.X);
            }
            protected override void OnMouseUp(MouseEventArgs e){
                base.OnMouseUp(e); sliding=false; Capture=false;
            }
            protected override void OnMouseCaptureChanged(EventArgs e){
                base.OnMouseCaptureChanged(e); if(!Capture)sliding=false;
            }
            protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e); Invalidate();}
            protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e); Invalidate();}
            protected override bool IsInputKey(Keys key){
                return key==Keys.Left||key==Keys.Right||key==Keys.Home||key==Keys.End||base.IsInputKey(key);
            }
            protected override void OnKeyDown(KeyEventArgs e){
                base.OnKeyDown(e);
                switch(e.KeyCode){
                    case Keys.Left: Change(value-1);break;
                    case Keys.Right: Change(value+1);break;
                    case Keys.Home: Change(minimum);break;
                    case Keys.End: Change(maximum);break;
                    default: return;
                }
                e.Handled=true;
            }
            protected override void OnPaint(PaintEventArgs e){
                var g=e.Graphics;
                g.Clear(BackColor); LedgerPaint.Prepare(g,Width/(float)width);
                Color color=Enabled?purple:Color.FromArgb(161,167,190);
                LedgerPaint.Label(g,label,13.5f,Enabled?LedgerPaint.Ink:LedgerPaint.Muted,3,1,width-45,26);
                LedgerPaint.Right(g,value+unit,14,color,width-61,1,58,26,true);
                float x=9+(width-18)*(value-minimum)/(float)(maximum-minimum);
                LedgerPaint.Fill(g,LedgerPaint.Track,9,37,width-18,6,6);
                LedgerPaint.Fill(g,color,9,37,x-9,6,6);
                LedgerPaint.Fill(g,color,x-7,33,14,14,14);
                LedgerPaint.Fill(g,Color.White,x-3,37,6,6,6);
                if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,new Rectangle(1,1,width-2,53));
            }
        }
    }
}
