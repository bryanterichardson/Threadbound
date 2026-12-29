using System;
using System.Reflection;
using System.Linq;
using HarmonyLib;
using UnityEngine;
namespace Threadbound {
    // Adapts the 1.0.4 cocoon instead of intercepting damage twice.
    internal static class Spectator {
        static object core;
        static Action hideCocoonHud;
        // ESR's own hint offers give-up and strike prompts do not reflect party rules.
        static bool UseVanillaHint(){
            if(!Enabled)return true;
            hideCocoonHud();return false;
        }
        static PropertyInfo down, cocoon;
        static MethodInfo revive,intercept;
        static bool enteringRetry;
        public static Board Current;
        public static bool Active;
        public static bool Watching {get{return core!=null && (bool)down.GetValue(core,null);}}
        internal static bool Enabled {get{return Active && Current!=null && Current.Members.Length>=2 && Current.Phase!=Phase.Full;}}
        public static void Bind(){
            var t=Type.GetType("EnemySyncRevamped.Client.LocalCocoon, EnemySyncRevamped",true);
            var host=t.GetNestedType("CocoonHost",BindingFlags.NonPublic);
            var c=AccessTools.Field(t,"Core").GetValue(null);
            var ct=c.GetType();
            down=AccessTools.Property(ct,"IsDown"); cocoon=AccessTools.Property(ct,"IsCocooned");
            revive=AccessTools.Method(ct,"Revive");
            intercept=AccessTools.Method(ct,"InterceptHealthLoss",new Type[]{typeof(int)});
            if(down==null||cocoon==null||revive==null)throw new MissingMemberException();
            var h=new Harmony("threadbound.spectator");
            h.Patch(AccessTools.Method(ct,"OnStrike"),prefix:new HarmonyMethod(typeof(Spectator),"BeginStrike"),
                postfix:new HarmonyMethod(typeof(Spectator),"EndStrike"));
            h.Patch(AccessTools.PropertyGetter(host,"GiveUpPressed"),postfix:new HarmonyMethod(typeof(Spectator),"GiveUp"));
            h.Patch(AccessTools.PropertyGetter(host,"OtherStandingPlayers"),postfix:new HarmonyMethod(typeof(Spectator),"Count"));
            var hud=t.Assembly.GetType("EnemySyncRevamped.Client.CocoonHud",true);
            hideCocoonHud=(Action)Delegate.CreateDelegate(typeof(Action),AccessTools.Method(hud,"Hide"));
            h.Patch(AccessTools.Method(hud,"Update"),prefix:new HarmonyMethod(typeof(Spectator),"UseVanillaHint"));
            core=c;
            BindRules(h,t.Assembly);
            try{
                var sync=t.Assembly.GetType("EnemySyncRevamped.Client.EnemySync",true);
                var client=AccessTools.Field(sync,"Client").GetValue(null);
                changeEnemyRoom=(Action<string>)Delegate.CreateDelegate(typeof(Action<string>),client,
                    AccessTools.Method(client.GetType(),"OnRoomChanged",new[]{typeof(string)}));
                h.Patch(AccessTools.Method(typeof(GameManager),"PlayerDead",new[]{typeof(float)}),
                    postfix:new HarmonyMethod(typeof(Spectator),"LeaveOnDeath"));
            }catch(Exception e){Debug.LogWarning("Threadbound enemy visit reset unavailable: "+e.Message);}
            try{EnemyWatch.Install(h,t.Assembly);}
            catch(Exception e){Debug.LogWarning("Threadbound enemy watch unavailable: "+e.Message);}
            Presentation.Install(h,t.Assembly);
            try{
                h.Patch(AccessTools.Method(typeof(HeroBox),"TakeDamageFromDamager",new[]{typeof(DamageHero),typeof(GameObject)}),
                    prefix:new HarmonyMethod(typeof(Spectator),"AllowContact"));
            }catch(Exception e){Debug.LogWarning("Threadbound cocoon contact filter unavailable: "+e.Message);}
        }
        // This coroutine starts on actual death, not downing or falling into hazards.
        // End our visit before the save/fade wait. Otherwise a slow client keeps
        // the previous enemy snapshot alive for teammates already on the way back.
        // ESR drops that snapshot only after the last player leaves the room.
        static Action<string> changeEnemyRoom;
        static void LeaveOnDeath(){
            if(!Enabled)return;
            try{changeEnemyRoom(String.Empty);}
            catch(Exception e){Debug.LogWarning("Threadbound enemy visit reset failed: "+e.Message);}
        }
        internal static void BossTitle(HutongGames.PlayMaker.Actions.DisplayBossTitle __instance){
            try{FightSignals.Title(__instance.Owner);}
            catch(Exception e){Debug.LogWarning("Threadbound title unavailable: "+e.Message);}
        }
        internal static bool Locked(){
            var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if(BossSceneController.IsBossScene)return true;
            var sample=Readout.Sample();
            if(FightSignals.UnknownTitle || sample.Engaged || sample.Mode==Mode.Loading)return true;
            return Current!=null && Current.Members.Any(p=>p.Room==scene.name && p.S.Engaged);
        }
        static bool BeginStrike(out bool __state){
            __state=Enabled && Watching && (bool)cocoon.GetValue(core,null);
            return AllowStrike();
        }
        static void EndStrike(bool __state){
            if(!__state || Watching)return;
            try{Revival.OnBreak();}
            catch(Exception e){Debug.LogWarning("Threadbound revive landing unavailable: "+e.Message);}
        }
        static bool AllowStrike(){
            if(!Enabled)return true;
            return Current.Retry==0 && !Locked() && !GameManager.instance.isPaused && Current.Phase!=Phase.Wipe;
        }
        // The local hero stays in the room while hidden. Stop enemy hits before
        // HeroBox buffers them and checks for a parry. Keep terrain recovery,
        // the remote revival trigger and forced wipes on their normal paths.
        static bool AllowContact(DamageHero __0,HeroController ___heroCtrl){
            if(!Enabled || __0==null || ___heroCtrl!=HeroController.instance ||
               (__0.damagePropertyFlags & GlobalEnums.DamagePropertyFlags.Self)!=0)return true;
            try{if(!Revival.Contact(__0,___heroCtrl))return false;}
            catch(Exception e){Debug.LogWarning("Threadbound landing check unavailable: "+e.Message);}
            var hazard=__0.hazardType;
            if(hazard!=GlobalEnums.HazardType.ENEMY && hazard!=GlobalEnums.HazardType.EXPLOSION)return true;
            if(core!=null && (bool)cocoon.GetValue(core,null))return false;
            return hazard!=GlobalEnums.HazardType.ENEMY || EnemyWatch.AllowContact(__0);
        }
        static bool CanHit(Component __instance,HitInstance __0,ref IHitResponder.HitResponse __result){
            if(Enabled){
                try{CocoonJump.OnContact(__instance,__0);}
                catch(Exception e){Debug.LogWarning("Threadbound cocoon rebound "+e.Message);}
            }
            if(AllowStrike())return true;
            __result=IHitResponder.Response.None;return false;
        }
        internal static void BindRules(Harmony h,Assembly assembly){
            h.Patch(AccessTools.Method(typeof(HutongGames.PlayMaker.Actions.DisplayBossTitle),"OnEnter"),postfix:new HarmonyMethod(typeof(Spectator),"BossTitle"));
            h.Patch(AccessTools.Method(assembly.GetType("EnemySyncRevamped.Client.RemoteCocoonHitbox",true),"Hit"),prefix:new HarmonyMethod(typeof(Spectator),"CanHit"));
        }
        static void GiveUp(ref bool __result){if(Enabled)__result=false;}
        static void Count(ref int __result){
            if(!Enabled)return;
            var b=Current;
            if(enteringRetry || (b.Phase==Phase.Waiting && Watching)){__result=1;return;}
            __result=b.Members.Count(p=>p.Id!=b.Self && p.S.Standing);
        }
        public static bool DownForRetry(){
            if(!Enabled || Current.Retry==0 || Watching || intercept==null || !Readout.Sample().RetryReady)return false;
            // Let the usual all-down detector handle death, rosaries and checkpoint.
            // The last survivor must be allowed to enter a cocoon for this tick.
            try{enteringRetry=true;return (bool)intercept.Invoke(core,new object[]{999});}
            finally{enteringRetry=false;}
        }
        public static bool Rescue(){
            if(!Watching || !(bool)cocoon.GetValue(core,null))return false;
            revive.Invoke(core,null);return true;
        }
    }
}
