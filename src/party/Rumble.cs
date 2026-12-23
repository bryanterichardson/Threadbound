using System;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace Threadbound {
    // SSMP replays the other player's attacks locally. Suppress only the
    // vibration requests created in that call, or on a remote attack object.
    static class Rumble {
        [ThreadStatic] static int replayDepth;
        static Panel panel;
        public static void Install(Panel owner){
            panel=owner;
            try{
                var h=new Harmony("threadbound.localfeedback");
                var remote=typeof(SSMP.Api.Client.IClientApi).Assembly.GetType("SSMP.Animation.AnimationManager",true);
                Replay(h,remote,"OnPlayerAnimationUpdate");
                const string client="EnemySyncRevamped.Client.";
                var enemy=AccessTools.TypeByName(client+"SyncedEnemy");
                Replay(h,enemy,"PlayHitEffect");
                Replay(h,enemy,"TakeHit","Hit");
                Replay(h,AccessTools.TypeByName(client+"RemoteCocoons"),"OnState");
                var local=AccessTools.TypeByName(client+"LocalCocoon+UnityHero");
                Replay(h,local,"PlayStrikeFeedback");
                Replay(h,local,"PlayBreakFeedback");
                var fx=AccessTools.TypeByName(client+"CocoonFeedback");
                if(fx!=null)h.Patch(AccessTools.Method(fx,"SpawnImpact"),prefix:Hook("Remember"));
                foreach(var method in typeof(VibrationManager).GetMethods(AccessTools.all)
                    .Where(m=>m.Name=="PlayVibrationClipOneShot"))
                    h.Patch(method,prefix:Hook("Allow"));
                foreach(var name in new[]{"NailAttackBase","VibrationPlayer","VibrationPlayerAdvanced"}){
                    var method=AccessTools.Method(AccessTools.TypeByName(name),name=="NailAttackBase"?"PlayVibration":"Play");
                    if(method!=null)h.Patch(method,prefix:Hook("LocalObject"));
                }
            }catch(Exception e){Debug.LogWarning("Threadbound controller feedback unavailable: "+e.Message);}
        }
        static void Replay(Harmony h,Type owner,string name,string before="Enter"){
            if(owner==null)return;
            var method=AccessTools.Method(owner,name);
            if(method!=null)h.Patch(method,prefix:Hook(before),finalizer:Hook("Leave"));
        }
        static void Hit(ushort __2,out int __state){
            __state=replayDepth;
            var party=Spectator.Current;
            if(party!=null && party.Self!=__2)replayDepth++;
        }
        static HarmonyMethod Hook(string name){return new HarmonyMethod(typeof(Rumble),name);}
        static void Enter(out int __state){__state=replayDepth;replayDepth++;}
        static void Leave(int __state){replayDepth=__state;}
        static bool Allow(){return replayDepth==0;}
        // An impact prefab can enter PlayMaker on the next frame, outside
        // the replay call. Match only that short-lived effect at its origin.
        static readonly Vector3[] impacts=new Vector3[8];
        static readonly int[] until=new int[8];
        static int cursor;
        static void Remember(Vector3 __0){
            if(replayDepth==0)return;
            cursor=(cursor+1)%impacts.Length;
            impacts[cursor]=__0;
            until[cursor]=Time.frameCount+2;
        }
        static bool LocalObject(Component __instance){
            if(replayDepth!=0)return false;
            if(!Spectator.Active || !__instance || panel==null)return true;
            try{
                var source=__instance.transform;
                if(source.name.StartsWith("Strike Nail",StringComparison.Ordinal)){
                    for(int i=0;i<until.Length;i++)
                        if(until[i]>=Time.frameCount && (impacts[i]-source.position).sqrMagnitude<.01f)return false;
                }
                foreach(var p in panel.Api.ClientManager.Players){
                    if(!p.IsInLocalScene || p.PlayerObject==null)continue;
                    if(source.IsChildOf(p.PlayerObject.transform))return false;
                }
            }catch(Exception){return true;}
            return true;
        }
    }
}
