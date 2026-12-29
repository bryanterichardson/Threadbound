using System;
using System.Collections.Generic;
using System.Reflection;
using EnemySyncRevamped.Core;
using EnemySyncRevamped.Core.Client;
using EnemySyncRevamped.Protocol;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Threadbound {
    // Let Enemy Sync decide authority, damage, deaths and boss turns. Work only
    // with ordinary enemies from this visit, never scene-wide AI or time scale.
    static class EnemyWatch {
        static EnemySyncClient client;
        static FieldInfo core;
        static float next;
        static int scene;
        static bool watching,shared,disabled;
        static readonly Dictionary<EnemyCore,Hold> held=new Dictionary<EnemyCore,Hold>();
        static readonly List<EnemyCore> release=new List<EnemyCore>();
        public static void Install(Harmony h,Assembly library){
            core=AccessTools.Field(library.GetType("EnemySyncRevamped.Client.SyncedEnemy",true),"Core");
            var sync=library.GetType("EnemySyncRevamped.Client.EnemySync",true);
            client=(EnemySyncClient)AccessTools.Field(sync,"Client").GetValue(null);
            h.Patch(AccessTools.Method(typeof(RangeAttackGroup),"FixedUpdate"),
                prefix:new HarmonyMethod(typeof(EnemyWatch),"CleanTargets"));
            h.Patch(AccessTools.Method(typeof(DashStabNailAttack),"DoHitResponse"),
                prefix:new HarmonyMethod(typeof(EnemyWatch),"CanRecoil"));
            Ambient.Install(h,client);
        }
        // A despawned target in this native list throws every physics step.
        static void CleanTargets(TrackTriggerObjects ___groupRange){
            if(!Spectator.Enabled || ___groupRange==null)return;
            var targets=___groupRange.insideObjectsList;
            if(targets!=null)for(int i=targets.Count-1;i>=0;i--)if(!targets[i])targets.RemoveAt(i);
        }
        static bool CanRecoil(HeroController ___heroController){
            return !Spectator.Enabled || ___heroController!=null;
        }
        // The local copy of a distant enemy has no controller after a down.
        // Suspend only its native updates, leaving sync, death and handoff alive.
        sealed class Hold {
            readonly List<PlayMakerFSM> paused=new List<PlayMakerFSM>();
            readonly Rigidbody2D rb;
            readonly RigidbodyConstraints2D previous;
            public Hold(Component actor){
                rb=actor.GetComponent<Rigidbody2D>();
                if(rb!=null){previous=rb.constraints;rb.constraints=RigidbodyConstraints2D.FreezeAll;}
                foreach(var f in actor.GetComponents<PlayMakerFSM>()){
                    if(!f.isActiveAndEnabled || f.Fsm==null || f.Fsm.ManualUpdate)continue;
                    paused.Add(f);f.Fsm.ManualUpdate=true;
                }
            }
            public void Restore(){
                foreach(var f in paused)if(f!=null && f.Fsm!=null)f.Fsm.ManualUpdate=false;
                if(rb!=null && rb.constraints==RigidbodyConstraints2D.FreezeAll)rb.constraints=previous;
            }
        }
        static bool CanHold(EnemyCore e){
            return watching && !e.IsLarge && !e.IsDeadNet && !e.InGrace &&
                e.EffectiveRole==GroupRole.Unowned && e.Body.IsActive && !e.Body.IsDead && e.Body.Hp>0;
        }
        public static void Clear(){
            foreach(var hold in held.Values)hold.Restore();
            held.Clear();watching=shared=false;
            Ambient.Tick(false,Vector2.zero);
        }
        public static void Tick(Board b,float now){
            if(client==null || disabled)return;
            try{
                if(b==null && !watching && !shared && held.Count==0)return;
                if(now<next && b!=null && (!watching || Spectator.Watching))return;
                var g=GameManager.instance;
                var room=SceneManager.GetActiveScene();
                if(scene!=room.handle){Clear();scene=room.handle;}
                if(b==null || !Spectator.Enabled || !client.Active || g==null || g.IsInSceneTransition ||
                    !g.IsGameplayScene() || client.CurrentRoom!=room.name){
                    if(shared || watching || held.Count>0)Clear();
                    return;
                }
                bool down=Spectator.Watching;
                next=now+.2f;
                bool fight=b.ArenaGather || b.Retry!=0 || BossSceneController.IsBossScene ||
                    Array.Exists(b.Members,p=>p.Room==room.name && (p.S.Engaged || p.S.Unmapped));
                watching=down && !fight;
                shared=!fight && client.HasAudience;
                release.Clear();
                foreach(var item in held)if(!CanHold(item.Key) || client.Get(item.Key.Id)!=item.Key){
                    item.Value.Restore();release.Add(item.Key);
                }
                foreach(var key in release)held.Remove(key);
                if(!shared && !watching){Ambient.Tick(false,Vector2.zero);return;}
                var hero=HeroController.instance;
                if(hero==null || !hero.isHeroInPosition || g.isPaused)return;
                Vector2 pos=hero.transform.position;
                foreach(var e in client.Roots){
                    if(e.IsLarge || e.IsDeadNet || !e.Body.IsActive || e.Body.IsDead ||
                        e.EffectiveRole!=GroupRole.Unowned || e.InGrace)continue;
                    var actor=e.Body as Component;
                    if(!actor || ((Vector2)actor.transform.position-pos).sqrMagnitude>900)continue;
                    if(down){
                        if(CanHold(e) && !held.ContainsKey(e))held.Add(e,new Hold(actor));
                    }else if(shared && client.Host.HeroCanFight && e.Body.Hp>0){
                        // Start syncing before a fast enemy reaches melee range.
                        // Use the server's normal handover radius and claim cooldown.
                        client.RequestClaim(e,ClaimReason.Proximity);
                    }
                }
                Ambient.Tick(shared,pos);
            }catch(Exception e){
                disabled=true;Clear();Debug.LogWarning("Threadbound enemy watch stopped: "+e.Message);
            }
        }
        public static bool AllowContact(DamageHero source){
            if(!shared || disabled || client==null || !client.Active || Spectator.Current.ArenaGather)return true;
            var hm=source.GetComponentInParent<HealthManager>();
            if(!hm)return true;
            var body=hm.GetComponent(core.DeclaringType);
            var e=body==null?null:core.GetValue(body) as EnemyCore;
            if(e==null || e.Root.IsLarge)return true;
            if(e.IsDeadNet || e.Root.IsDeadNet)return false;
            if(e.Root.EffectiveRole!=GroupRole.Puppet)return true;
            if(!e.HasRemotePose || client.Now-e.RemotePoseTime>EnemySyncClient.OwnerSilentAfter)return false;
            // Ignore a collider left behind by a hidden/teleported copy. Detached
            // projectiles and visible child attacks retain their own hit rules.
            if(source.gameObject==hm.gameObject && !e.RemotePose.Solid)return false;
            var visual=hm.GetComponent<Renderer>();
            if((!e.RemotePose.Visible || (visual!=null && (!visual.enabled || visual.forceRenderingOff))) &&
                !Visible(hm))return false;
            Vector2 offset=(Vector2)hm.transform.position-new Vector2(e.RemotePose.X,e.RemotePose.Y);
            return offset.sqrMagnitude<=36;
        }
        static bool Visible(HealthManager hm){
            foreach(var r in hm.GetComponentsInChildren<Renderer>())
                if(r.enabled && !r.forceRenderingOff && !(r is ParticleSystemRenderer))return true;
            return false;
        }
    }
}
