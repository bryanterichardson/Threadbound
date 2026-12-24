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
        static readonly string[] ColorNames={"Sky","Amber","Mint","Violet"};
        static string ColorName(byte slot){return slot<4?ColorNames[slot]:"Auto";}
        void DrawColors(){
            Label(320,389,230,27,"Cloak color",17,Gold);
            Label(495,389,465,27,pick==PartyRoom.Auto?"Pick a color or keep Auto.":"Choose your color again for Auto.",16,Muted,TextAnchor.MiddleRight);
            for(byte i=0;i<4;i++){
                int x=320+i*162;
                var holder=room.Holder(i);
                string tag=holder==null?"":holder.Id==room.Self?"  ·  You":"  ·  P"+(Array.IndexOf(room.People,holder)+1);
                Button(x,419,154,ColorName(i)+tag,"color/"+i,CanPick && room.Available(i));
                Fill(x,419,154,5,PartyColors.For(i));
            }
        }
        void IndexActions(){
            // Unity can continue updating while skipping OnGUI. Register the
            // exact same enabled actions without requiring a rendered frame.
            indexing=true;buttons=0;
            try{Draw();if(selected>=buttons)selected=0;}finally{indexing=false;}
        }
        void Draw(){
            Fill(0,0,1280,720,new Color(.035f,.03f,.06f,.81f));
            Fill(276,76,728,568,Ink);Fill(276,76,728,2,Gold);Fill(276,642,728,2,Gold);
            Label(320,102,290,28,"T H R E A D B O U N D",16,Gold);
            Label(605,102,355,28,Service.Name,17,Muted,TextAnchor.MiddleRight);
            string heading=page==Page.Code?"Join by code":page==Page.Lookup?"Finding party…":page==Page.InviteList?"Invite friends":page==Page.ConfirmInvite?"Send an invitation?":page==Page.Home?"Play with friends":page==Page.Friends?"Join a friend":page==Page.Room?"Your party":creating?"Creating party…":"Joining party…";
            Label(320,142,640,58,heading,38,Color.white);
            Fill(320,210,640,1,new Color(.32f,.29f,.37f));
            switch(page){
                case Page.Home:
                    Label(320,231,645,32,"Steam friends only     /     Up to 4 players     /     Separate co-op saves",18,Mint);
                    Button(320,295,640,"Host a party","host",Service.Available);
                    Button(320,357,640,"Join a friend","browse",Service.Available);
                    Button(320,419,640,"Join by code","code",Service.Available);
                    Label(320,475,640,32,Service.Available?"Choose your save after the host starts.":"Open Steam in online mode and restart Threadbound.",17,Muted);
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
                case Page.ConfirmInvite:
                    Label(320,240,640,54,recipient.Name,28,Mint);
                    Label(320,326,640,38,"Your friend should open Threadbound before accepting.",18,Muted);
                    Button(320,528,280,"Cancel","back");
                    Button(620,528,340,"Send Steam invite","send");break;
                case Page.InviteList:
                    Label(320,218,640,37,"PARTY CODE     "+Code+"      /      Online Steam friends",18,Mint);
                    if(friends.Length==0)Label(320,310,640,42,"No more friends online. Share your code instead.",20,Muted);
                    int fy=263;
                    foreach(var f in friends.Skip(offset).Take(4)){
                        Button(320,fy,640,f.Name+(f.Ready?"     ·     In Silksong":""),"ask/"+f.Id);fy+=56;
                    }
                    Button(320,528,160,"Back","back");
                    if(friends.Length>4)Button(494,528,154,"More","more");
                    Button(660,528,300,"Copy party code","copy");break;
                case Page.Friends:
                    if(friends.Length==0){
                        Label(320,258,640,42,"No friends hosting Threadbound yet",24,Color.white);
                        Label(320,310,640,32,"Ask your friend to host a party or send you their party code.",17,Muted);
                    }
                    int y=232;
                    foreach(var f in friends.Skip(offset).Take(4)){
                        Button(320,y,640,"Join   ·   "+f.Name,"join/"+f.Id);y+=58;
                    }
                    Button(320,528,160,"Back","back");
                    if(friends.Length>4)Button(494,528,154,"More","more");
                    Button(660,528,300,"Open Steam Friends","overlay");break;
                case Page.Room:
                    Label(320,219,290,38,"PARTY CODE   "+Code,22,Mint);
                    Label(640,219,320,38,"Steam friends only     "+room.People.Length+" / 4",17,Muted,TextAnchor.MiddleRight);
                    int row=256,number=1;
                    foreach(var p in room.People){
                        var color=PartyColors.For(p.ColorSlot);
                        Fill(320,row+8,15,15,color);
                        Label(345,row,335,31,"P"+number+"   "+p.Name+(p.Id==room.Self?"  (you)":""),18,Color.white);
                        Label(685,row,155,31,ColorName(p.ColorSlot)+(p.Claimed?"":"  ·  Auto"),17,color);
                        Label(840,row,120,31,p.Id==room.Owner?"Host":p.Ready?"Ready":"Waiting",17,p.Ready?Mint:Muted,TextAnchor.MiddleRight);
                        row+=32;number++;
                    }
                    string hint=room.Host?(room.People.Length==1?"Invite friends now, or start alone. Friends can join later.":room.CanStart?"Everyone is ready. Choose your campaign save next.":"Waiting for everyone to ready up.") :
                        room.Phase=="slots"?"Host is choosing a save. Your save selection opens next.":ready?"Ready. Waiting for the host to start.":"Ready up when you want to play.";
                    if(lateJoin && room.Phase=="live")hint="Party in progress. Pick a color, then join.";
                    Label(320,473,640,35,hint,18,Muted);
                    if(room.Host){
                        Button(320,528,200,"Invite Friends","invite");
                        Button(530,528,200,room.People.Length==1?"Start alone":"Start together","start",room.CanStart);
                    }else if(lateJoin && room.Phase=="live")Button(320,528,300,"Join party","enter");
                    else Button(320,528,300,ready?"Unready":"Ready up","ready",room.Phase=="wait");
                    Button(740,528,112,"Copy","copy");Button(862,528,98,"Leave","back");
                    DrawColors();break;
                default:
                    Label(320,290,640,42,"Connecting through Steam…",21,Muted);
                    Button(320,528,190,"Cancel","back");break;
            }
            Label(320,590,645,32,status!=""?status:pad?(page==Page.Code?"D-pad  Move      A  Type      X  Delete      Y  Join      B  Back":"D-pad or stick  Move      A  Confirm      B  Back"):page==Page.Code?"Type or paste code      Enter  Join      Esc  Back":"Arrow keys  Select      Enter  Confirm      Esc  Back",16,status!=""?Gold:Muted);
        }
        void OnGUI(){
            if(!Visible){
                if(page==Page.Connecting)GUI.Box(new Rect(Screen.width/2-180,Screen.height/2-25,360,50),"Connecting to host…");
                if(Time.realtimeSinceStartup<noticeEnd && status!="")GUI.Box(new Rect(15,160,390,32),status);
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
