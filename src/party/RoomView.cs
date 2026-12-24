using System;
using System.Linq;
using UnityEngine;
namespace Threadbound {
    public sealed partial class RoomMenu {
        int selected,buttons;
        float acceptAfter;
        string choice;
        static readonly Color Gold=new Color(1f,.82f,.54f),Ink=new Color(.075f,.065f,.105f),Muted=new Color(.74f,.73f,.8f),Mint=new Color(.55f,.92f,.8f);
        bool indexing;
        void Fill(float x,float y,float w,float h,Color color){
            if(indexing)return;
            GUI.color=color;GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture);GUI.color=Color.white;
        }
        void Label(float x,float y,float w,float h,string text,int size,Color color,TextAnchor align=TextAnchor.MiddleLeft){
            if(indexing)return;
            var style=new GUIStyle(GUI.skin.label){fontSize=size,alignment=align,richText=false,wordWrap=false,clipping=TextClipping.Clip};
            style.normal.textColor=color;
            GUI.Label(new Rect(x,y,w,h),text,style);
        }
        void Button(int x,int y,int w,string text,string action,bool enabled=true){
            if(indexing){
                if(enabled)actions[buttons++]=action;
                return;
            }
            var r=new Rect(x,y,w,48);
            var ev=Event.current;
            bool hover=r.Contains(ev.mousePosition);
            int index=enabled?buttons++:-1;
            if(enabled)actions[index]=action;
            if(enabled && hover && ev.type==EventType.MouseMove)selected=index;
            bool focus=enabled && ((hover && !pad) || index==selected);
            Fill(x,y,w,48,focus?Gold:enabled?new Color(.21f,.19f,.26f):new Color(.13f,.12f,.17f));
            Label(x+7,y,w-14,48,text,19,focus?Ink:enabled?Color.white:Muted,TextAnchor.MiddleCenter);
            if(!enabled || Time.realtimeSinceStartup<acceptAfter)return;
            if(hover && ev.type==EventType.MouseDown && ev.button==0){
                choice=action;ev.Use();
            }
        }
        void Swatch(Seat person,int slot,int x,int y){
            bool mine=person.Id==room.Self;
            bool chosen=person.ColorSlot==slot;
            bool locked=mine && !room.Available((byte)slot);
            bool active=mine && CanEdit && !locked;
            int n=active?buttons++:-1;
            if(active)actions[n]="color/"+slot;
            if(indexing)return;
            var ev=Event.current;
            var box=new Rect(x,y,36,32);
            bool hover=active && box.Contains(ev.mousePosition);
            if(hover && ev.type==EventType.MouseMove)selected=n;
            var dye=PartyColors.For((byte)slot);
            Fill(x,y,36,32,Color.Lerp(Ink,dye,chosen?1f:active?.69f:.18f));
            if(chosen){
                Border(new Rect(x-2,y-2,40,36),Color.white,2);
                Fill(x+13,y+11,10,10,Ink);
            }
            if(locked){
                Fill(x+13,y+15,10,8,Muted);Border(new Rect(x+16,y+11,4,6),Muted,2);
            }
            if(active && (selected==n || (hover && !pad)))Border(new Rect(x-4,y-4,44,40),Gold,2);
            if(hover && ev.type==EventType.MouseDown && ev.button==0 && Time.realtimeSinceStartup>=acceptAfter){
                choice=actions[n];ev.Use();
            }
        }
        void IndexActions(){
            // Unity can continue updating while skipping OnGUI. Register the
            // exact same enabled actions without requiring a rendered frame.
            indexing=true;buttons=0;
            try{Draw();if(selected>=buttons)selected=0;}finally{indexing=false;}
        }
        void Draw(){
            if(page==Page.Editor){DrawEditor();return;}
            Fill(0,0,1280,720,new Color(.035f,.03f,.06f,.81f));
            Fill(276,76,728,568,Ink);Fill(276,76,728,2,Gold);Fill(276,642,728,2,Gold);
            Label(320,102,290,28,"T H R E A D B O U N D",16,Gold);
            Label(605,102,355,28,Service.Name,17,Muted,TextAnchor.MiddleRight);
            string heading=page==Page.Code?"Join by code":page==Page.Lookup?"Finding party…":page==Page.Home?"Play with friends":page==Page.Room?"Your party":creating?"Creating party…":"Joining party…";
            Label(320,142,640,58,heading,38,Color.white);
            Fill(320,210,640,1,new Color(.32f,.29f,.37f));
            switch(page){
                case Page.Home:
                    Label(320,231,645,32,"Steam friends only     /     Up to 4 players     /     Separate co-op saves",18,Mint);
                    Button(320,295,640,"Host a party","host",Service.Available);
                    Button(320,357,640,"Join by code","code",Service.Available);
                    Label(320,426,640,32,Service.Available?"Share the six-character code with your Steam friends.":"Open Steam in online mode and restart Threadbound.",17,Muted);
                    Button(320,528,175,"Back","back");break;
                case Page.Code:
                    Label(320,216,640,53,String.Join("   ",typed.PadRight(6,'_').Select(c=>c.ToString())),31,Mint,TextAnchor.MiddleCenter);
                    for(int i=0;i<36;i++)Button(320+i%9*72,275+i/9*56,64,JoinCode.Keys[i].ToString(),"key/"+JoinCode.Keys[i]);
                    Button(320,518,188,"Delete","delete");
                    Button(520,518,240,"Join party","lookup");
                    Button(772,518,188,"Back","back");break;
                case Page.Lookup:
                    Label(320,280,640,65,"Looking for "+typed+" among Steam friends…",23,Mint);
                    Button(320,528,180,"Cancel","back");break;
                case Page.Room:
                    Label(320,219,290,38,"PARTY CODE   "+Code,22,Mint);
                    Label(640,219,320,38,"Steam friends only     "+room.People.Length+" / 4",17,Muted,TextAnchor.MiddleRight);
                    // Register the primary action first so a controller can ready up immediately.
                    if(room.Host)Button(320,543,280,room.People.Length==1?"Start alone":"Start together","start",room.CanStart);
                    else if(lateJoin && room.Phase=="live")Button(320,543,280,"Join party","enter");
                    else Button(320,543,280,ready?"Unready":"Ready up","ready",room.Phase=="wait");
                    Button(612,543,215,"Copy party code","copy");Button(839,543,121,"Leave","back");
                    Button(320,452,216,"Design cloak","design",CanEdit);
                    Label(552,452,415,48,design==null?"Optional. Choose a color in your row.":"Design saved. Press F3 in game to wear it.",17,Muted);
                    int row=258;
                    foreach(var p in room.People){
                        bool mine=p.Id==room.Self;
                        if(mine)Fill(312,row,656,46,new Color(.145f,.128f,.185f));
                        Label(322,row,48,46,"P"+p.Number,20,PartyColors.For(p.ColorSlot));
                        Label(372,row,mine?188:253,46,p.Name,18,Color.white);
                        if(mine)Label(563,row,60,46,"YOU",15,Gold,TextAnchor.MiddleRight);
                        for(int n=0;n<4;n++)Swatch(p,n,641+n*49,row+7);
                        Label(841,row,114,46,p.Id==room.Owner?"Host":p.Ready?"Ready":"Waiting",17,p.Ready?Mint:Muted,TextAnchor.MiddleRight);
                        row+=47;
                    }
                    string hint=room.Host?(room.People.Length==1?"Share your code or start alone. Friends can join later.":room.CanStart?"Everyone is ready. Choose your campaign save next.":"Waiting for everyone to ready up.") :
                        room.Phase=="slots"?"Host is choosing a save. Your save selection opens next.":ready?"Ready. Waiting for the host to start.":"Ready up when you want to play.";
                    if(lateJoin && room.Phase=="live")hint="Party in progress. Join when you’re ready.";
                    Label(320,502,640,36,hint,17,Muted);break;
                default:
                    Label(320,290,640,42,"Connecting through Steam…",21,Muted);
                    Button(320,528,190,"Cancel","back");break;
            }
            Label(320,597,645,32,status!=""?status:pad?(page==Page.Code?"D-pad  Move      A  Type      X  Delete      Y  Join      B  Back":"D-pad or stick  Move      A  Confirm      B  Back"):page==Page.Code?"Type or paste code      Enter  Join      Esc  Back":"Arrow keys  Select      Enter  Confirm      Esc  Back",16,status!=""?Gold:Muted);
        }
        void OnGUI(){
            if(!Visible){
                if(page==Page.Connecting)GUI.Box(new Rect(Screen.width/2-180,Screen.height/2-25,360,50),"Connecting to host…");
                return;
            }
            var ev=Event.current;
            if(Key(ev))return;
            var old=GUI.matrix;var tint=GUI.color;var depth=GUI.depth;
            try{
                GUI.depth=-500;
                float s=Math.Min(Screen.width/1280f,Screen.height/720f);
                GUI.matrix=Matrix4x4.TRS(new Vector3((Screen.width-1280*s)/2,(Screen.height-720*s)/2,0),Quaternion.identity,new Vector3(s,s,1));
                buttons=0;choice=null;Draw();
                if(selected>=buttons)selected=0;
            }finally{GUI.color=tint;GUI.matrix=old;GUI.depth=depth;}
            if(choice!=null){string action=choice;choice=null;Act(action);}
        }
    }
}
