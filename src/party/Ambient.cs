using System;
using System.Collections.Generic;
using EnemySyncRevamped.Core;
using EnemySyncRevamped.Core.Client;
using EnemySyncRevamped.Protocol;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Threadbound {
    // Scene spawners can pick different population sizes. ESR normally drops
    // motion for an unknown ID. Match only siblings of a repeated spawn that
    // this scene actually made. Never use a prefab name supplied by a peer.
    static class Ambient {
        sealed class Candidate {
            public string Key,Family;
            public uint Id,Prefab;
            public EntityStatePacket Pose;
            public double First,Last;
            public ISpawnedEnemy Copy;
            public EnemyCore Enemy;
            public bool Native;
            public int Ended=-1;
        }
        static readonly Dictionary<uint,Candidate> possible=new Dictionary<uint,Candidate>();
        static readonly HashSet<string> families=new HashSet<string>();
        static EnemySyncClient client;
        static int visit;
        static bool observing;
        // Bound new bodies and allocation attempts even in long or noisy visits.
        static int made;
        public static void Install(Harmony h,EnemySyncClient c){
            client=c;
            h.Patch(AccessTools.Method(typeof(SpawnTracker),"OnSpawned"),prefix:new HarmonyMethod(typeof(Ambient),"Natural"));
            h.Patch(AccessTools.Method(typeof(EnemySyncClient),"OnState"),postfix:new HarmonyMethod(typeof(Ambient),"Observe"));
            h.Patch(AccessTools.Method(typeof(EnemySyncClient),"OnDeath"),prefix:new HarmonyMethod(typeof(Ambient),"Death"));
        }
        static void Natural(SpawnTracker __instance,uint __0,EnemyCore __1,string __2){
            if(__instance!=client.Spawns || !client.Active || __0==0 || __1!=null || String.IsNullOrEmpty(__2))return;
            try{
                var scene=SceneManager.GetActiveScene();
                if(scene.name!=client.CurrentRoom)return;
                if(visit!=scene.handle){Clear();visit=scene.handle;}
                string family=scene.name+"|spawn|"+__0+"|"+__2+"|";
                // A genuine new spawn always has priority over a borrowed body.
                if(families.Count>=8 && !families.Contains(family))return;
                if(!families.Add(family)){
                    foreach(var c in possible.Values)if(c.Family==family && c.Copy!=null)Drop(c);
                    return;
                }
                uint prefab=Fnv1a.Hash(__2);
                for(int i=0;i<8;i++){
                    string key=family+i;
                    uint id=Fnv1a.Hash(key);
                    possible[id]=new Candidate{Family=family,Key=key,Id=id,Prefab=prefab};
                }
            }catch(Exception e){Stop(e);}
        }
        static void Observe(EnemySyncClient __instance,EntityStatePacket __0){
            Candidate c;
            if(!observing || __instance!=client || __0.EntityId!=__0.GroupId ||
                !possible.TryGetValue(__0.EntityId,out c) || c.Native || __0.Life<=c.Ended || c.Copy!=null ||
                client.Get(c.Id)!=null || __0.Hp<=0 || __0.Hp>=200 ||
                !(__0.X>=-20 && __0.Y>=-20 && __0.X<4096 && __0.Y<4096))return;
            var now=client.Now;
            if(c.Pose!=null && (__0.Life<c.Pose.Life || __0.Epoch<c.Pose.Epoch))return;
            if(c.Pose==null || c.Pose.Life!=__0.Life || c.Pose.Epoch!=__0.Epoch || now-c.Last>1.5)c.First=now;
            c.Pose=__0;c.Last=now;
        }
        static void Death(EnemySyncClient __instance,EntityDeathPacket __0){
            Candidate c;
            if(__instance!=client || !possible.TryGetValue(__0.EntityId,out c))return;
            // The game can reuse the same pooled actor. Only a newer life can
            // supersede this death, even if an older pose arrives out of order.
            c.Ended=Math.Max(c.Ended,(int)__0.Life);
            if(c.Pose!=null && c.Pose.Life<=c.Ended)c.Pose=null;
        }
        static void Drop(Candidate c){
            var copy=c.Copy;c.Copy=null;c.Pose=null;
            if(copy!=null && client.Get(c.Id)==c.Enemy && (c.Enemy.Body as Component)!=null){
                if(c.Enemy.EffectiveRole==GroupRole.Owner && !c.Enemy.IsDeadNet &&
                    visit==SceneManager.GetActiveScene().handle)client.ReleaseGroup(c.Enemy,false);
                copy.Discard();
            }
            c.Enemy=null;
        }
        public static void Clear(){
            observing=false;
            foreach(var c in possible.Values)if(c.Copy!=null)Drop(c);
            possible.Clear();families.Clear();made=0;
        }
        static void Stop(Exception e){
            Clear();Debug.LogWarning("Threadbound ambient sync skipped: "+e.Message);
        }
        static bool Repeated(string family){
            int count=0;
            foreach(var c in possible.Values){
                if(c.Family!=family || c.Copy!=null)continue;
                var e=client.Get(c.Id);
                if(e!=null && e.Key==c.Key && e.IsRuntimeSpawn && !e.IsLarge && !e.IsDeadNet &&
                   e.Body.IsActive && !e.Body.IsDead && ++count>=2)return true;
            }
            return false;
        }
        public static void Tick(bool same,Vector2 hero){
            if(possible.Count==0)return;
            if(visit!=SceneManager.GetActiveScene().handle){Clear();return;}
            observing=same;
            try{
                foreach(var c in possible.Values){
                    var e=client.Get(c.Id);
                    if(c.Copy!=null){
                        // A borrowed copy never becomes an independent enemy.
                        if(!same || e==null || e!=c.Enemy || c.Ended>=e.Life || e.IsDeadNet || !e.Body.IsActive ||
                            e.Role!=GroupRole.Puppet || client.Now-e.LastRemoteStateAt>EnemySyncClient.OwnerSilentAfter)
                            Drop(c);
                        continue;
                    }
                    if(e!=null){c.Native=true;continue;}
                    var p=c.Pose;
                    if(!same){c.Pose=null;continue;}
                    if(made>=8 || p==null || c.Native || p.Life<=c.Ended || client.Now-c.Last>.75 ||
                       c.Last-c.First<1.5 || (hero-new Vector2(p.X,p.Y)).sqrMagnitude>1600 ||
                       !Repeated(c.Family))continue;
                    made++;c.Pose=null;
                    var copy=client.Host.CreateSpawn(c.Prefab,p.X,p.Y);
                    if(copy==null)continue;
                    var enemy=copy.Register(c.Id,c.Key);
                    if(enemy==null){copy.Discard();continue;}
                    c.Copy=copy;c.Enemy=enemy;
                    enemy.IsRuntimeSpawn=true;
                    enemy.NextClaimAllowed=double.MaxValue;
                    enemy.FollowOwnerNow();
                    // Establish the current life before replaying delayed deaths.
                    enemy.OnRemoteState(p);
                    client.ReplayEarlyPackets();
                    if(enemy.Role!=GroupRole.Puppet || enemy.IsDeadNet){Drop(c);continue;}
                    Debug.Log("Threadbound matched missing scene enemy "+c.Id);
                    break;
                }
            }catch(Exception e){Stop(e);}
        }
    }
}
