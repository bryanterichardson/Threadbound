using System;
using InControl;
using UnityEngine;
namespace Threadbound {
    public sealed partial class RoomMenu {
        readonly string[] actions=new string[48];
        string typed="";
        bool pad,heldAccept,heldCancel,heldDelete,heldJoin;
        int direction;
        float repeatAfter;
        int column;
        void Move(int d){
            if(buttons<=0)return;
            if(page==Page.Room && Math.Abs(d)==2){
                // The action row comes first so Confirm keeps its usual default.
                // Move vertically to the same column of the other row.
                int split=0;
                while(split<buttons && !actions[split].StartsWith("color/"))split++;
                if(split>0 && split<buttons){
                    selected=selected<split?Math.Min(split+selected,buttons-1):Math.Min(selected-split,split-1);
                    return;
                }
            }
            if(page==Page.Code){
                // Four rows of nine keys and one row of three actions.
                int row=selected/9;
                if(Math.Abs(d)==1){
                    int size=row==4?3:9;
                    selected=row*9+(selected%9+d+size)%size;
                    column=(row==4?(selected-36)*3+1:selected%9);
                }else{
                    if(row!=4)column=selected%9;
                    row=(row+(d>0?1:4))%5;
                    selected=row==4?36+column/3:row*9+column;
                }
            }else selected=(selected+(d>0?1:-1)+buttons)%buttons;
        }
        void SelectCurrent(){
            if(selected>=0 && selected<buttons && actions[selected]!=null)Act(actions[selected]);
        }
        void ReadPad(InputDevice device,float now){
            if(device==null)return;
            bool accept=device.Action1.IsPressed,cancel=device.Action2.IsPressed;
            bool erase=device.Action3.IsPressed,submit=device.Action4.IsPressed;
            float x=device.LeftStickX.Value,y=device.LeftStickY.Value;
            int d=device.DPadLeft.IsPressed?-1:device.DPadRight.IsPressed?1:
                device.DPadUp.IsPressed?-2:device.DPadDown.IsPressed?2:
                Math.Max(Math.Abs(x),Math.Abs(y))<.55f?0:
                Math.Abs(x)>Math.Abs(y)?(x<0?-1:1):(y<0?2:-2);
            bool entering=now<acceptAfter;
            bool go=accept&&!heldAccept,back=cancel&&!heldCancel,del=erase&&!heldDelete,join=submit&&!heldJoin;
            heldAccept=accept;heldCancel=cancel;heldDelete=erase;heldJoin=submit;
            bool moved=d!=direction;
            direction=d;
            if(entering){repeatAfter=now+.33f;return;}
            if(d!=0 || go || back || del || join)pad=true;
            if(back){Act("back");return;}
            if(page==Page.Code && del){Act("delete");return;}
            if(page==Page.Code && join){Act("lookup");return;}
            if(d!=0 && (moved || now>=repeatAfter)){
                Move(d);repeatAfter=now+(moved?.36f:.135f);
            }
            if(go)SelectCurrent();
        }
        bool Key(Event ev){
            if(ev.type==EventType.MouseDown || ev.type==EventType.MouseMove)pad=false;
            if(ev.type!=EventType.KeyDown || Time.realtimeSinceStartup<acceptAfter)return false;
            var k=ev.keyCode;
            if(k>=KeyCode.JoystickButton0)return false;
            pad=false;
            if(k==KeyCode.Escape)Act("back");
            else if(k==KeyCode.UpArrow)Move(-2);
            else if(k==KeyCode.DownArrow)Move(2);
            else if(k==KeyCode.LeftArrow)Move(-1);
            else if(k==KeyCode.RightArrow)Move(1);
            else if(page==Page.Code && k==KeyCode.Backspace)Act("delete");
            else if(page==Page.Code && (k==KeyCode.Return || k==KeyCode.KeypadEnter))Act("lookup");
            else if(page==Page.Code && ev.control && k==KeyCode.V){
                string pasted=JoinCode.Clean(GUIUtility.systemCopyBuffer);
                if(pasted.Length==6){typed=pasted;selected=37;status="";}
                else status="Paste a six-character party code.";
            }else if(page==Page.Code && !ev.control && !ev.alt && JoinCode.Keys.IndexOf(char.ToUpperInvariant(ev.character))>=0)
                Act("key/"+char.ToUpperInvariant(ev.character));
            else if(k==KeyCode.Return || k==KeyCode.KeypadEnter || k==KeyCode.Space)SelectCurrent();
            else return false;
            ev.Use();return true;
        }
    }
}
