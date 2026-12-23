using System;
using System.Linq;
using HarmonyLib;
using UnityEngine;
namespace Threadbound {
    // Substitute the transform for just the native camera update. The character,
    // room, lock zones, hazard checkpoint and cocoon never move to the target.
    sealed class LocalView {
        const ushort Own=ushort.MaxValue;
        static Transform subject;
        static bool available;
        ushort selected=Own;
        bool down,held,automatic;
        float start;
        string label;
        public static void Bind(){
            try{
                new Harmony("threadbound.localview").Patch(AccessTools.Method(typeof(CameraTarget),"Update"),
                    prefix:new HarmonyMethod(typeof(LocalView),"Before"),
                    finalizer:new HarmonyMethod(typeof(LocalView),"Restore"));
                available=true;
            }catch(Exception e){Debug.LogWarning("Threadbound local camera unavailable "+e.Message);}
        }
        static void Before(ref Transform ___heroTransform,out Transform __state){
            __state=null;
            if(subject==null || !subject.gameObject.activeInHierarchy || !Spectator.Active || !Spectator.Watching ||
                ___heroTransform==null || GameManager.instance.IsInSceneTransition)return;
            __state=___heroTransform;
            ___heroTransform=subject;
        }
        static void Restore(ref Transform ___heroTransform,Transform __state){
            if(!ReferenceEquals(__state,null))___heroTransform=__state;
        }
        void Home(){selected=Own;label=null;subject=null;}
        public void Clear(){Home();down=automatic=false;}
        static bool Nearby(Member p,Board b){
            return p.Id!=b.Self && p.S.Standing && p.Room==Readout.Room;
        }
        public void Cycle(Board b){
            if(!down || b==null || !Spectator.Watching || GameManager.instance.isPaused)return;
            automatic=false;
            var next=b.Members.FirstOrDefault(p=>Nearby(p,b) && (selected==Own || p.Id>selected));
            Home();if(next!=null)selected=next.Id;
        }
        public void Tick(Panel panel,Board b,float now){
            if(!available || b==null || !Spectator.Active || !Spectator.Watching ||
                b.Phase==Phase.Wipe || GameManager.instance.IsInSceneTransition){
                if(down)Clear();return;
            }
            var device=InControl.InputManager.ActiveDevice;
            bool pressed=device!=null && device.RightBumper.IsPressed;
            if(!down){down=automatic=true;start=now;held=pressed;}
            if(!held && pressed && !panel.Api.UiManager.ChatBox.IsOpen && !RoomMenu.Picker)Cycle(b);
            held=pressed;
            if(automatic && now-start>=1f)Cycle(b);
            if(selected==Own)return;
            var p=b.Members.FirstOrDefault(x=>x.Id==selected && Nearby(x,b));
            if(p==null){Home();return;}
            var other=panel.Api.ClientManager.GetPlayer(p.Id);
            if(other==null || !other.IsInLocalScene || other.PlayerObject==null || !other.PlayerObject.activeInHierarchy){
                Home();return;
            }
            subject=other.PlayerObject.transform;
            label=p.Name;
        }
        public void Draw(){
            if(!down || GameManager.instance.isPaused || !Spectator.Watching)return;
            string name=label==null?"Your cocoon":RoomMenu.DisplayName(label);
            GUI.Box(new Rect(Screen.width/2-190,Screen.height-50,380,32),name+"     /     F7 or RB to cycle in this room");
        }
    }
}
