using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using GlobalEnums;
using UnityEngine;
using UnityEngine.SceneManagement;
using Control=TimeManager.TimeControlInstance;

namespace Threadbound {
    // FreezeMoment owns its unscaled timers, callbacks and timeSlowedCount.
    // Only neutralize the slowdown; let the owning coroutines finish normally.
    sealed class BossClock {
        static readonly FieldInfo instances=AccessTools.Field(typeof(TimeManager),"_timeControlInstances");
        static readonly ConditionalWeakTable<Control,object> impacts=new ConditionalWeakTable<Control,object>();
        int room=-1;
        float slow,normal;
        bool recovering,disabled;

        public static void Install(){
            // Only FreezeMoment uses the per-control overload. Other effects
            // can share the same modifier list, even during a fight.
            try{
                var method=AccessTools.Method(typeof(GameManager),"SetTimeScale",
                    new[]{typeof(Control),typeof(float),typeof(float)});
                new Harmony("threadbound.combatclock").Patch(method,
                    prefix:new HarmonyMethod(typeof(BossClock),"MarkImpact"));
            }catch(Exception e){Debug.LogWarning("Threadbound hit stop tracking unavailable: "+e.Message);}
        }
        static void MarkImpact(Control __0,float __1){
            if(__0!=null && __1<1f)impacts.GetOrCreateValue(__0);
        }

        void ClearDelay(){
            slow=normal=0;recovering=false;
        }

        public void Tick(bool connected,Board party){
            if(disabled)return;
            if(!connected){room=-1;ClearDelay();return;}
            int handle=SceneManager.GetActiveScene().handle;
            if(room!=handle){room=handle;ClearDelay();}
            var game=GameManager.instance;
            if(game==null || game.isPaused || (game.GameState!=GameState.PLAYING &&
               game.GameState!=GameState.EXITING_LEVEL) || TimeManager.TimeScale<.99f ||
               TimeManager.DebugTimeScale<.99f || TimeManager.PlatformBackgroundTimeScale<.99f){
                ClearDelay();return;
            }
            // Require many slow frames. Keep recovery armed through short gaps
            // between impacts, regardless of enemy count, title or victory flags.
            float real=Math.Min(.1f,Time.unscaledDeltaTime);
            if(Time.timeScale>=.4f && Time.deltaTime>=.4f*Time.unscaledDeltaTime){
                normal+=real;
                if(normal>=.5f)ClearDelay();
                return;
            }
            normal=0;slow+=real;
            bool wipe=party!=null && (party.Retry!=0 || party.Phase==Phase.Wipe);
            var hero=HeroController.instance;
            if(!recovering && slow<(wipe || (hero!=null && hero.cState.dead)?1f:2.5f))return;
            try{
                var active=instances==null?null:instances.GetValue(null) as List<Control>;
                if(active==null){disabled=true;return;}
                bool shake=TimeManager.CameraShakeTimeScale<=.05f;
                if(shake)TimeManager.CameraShakeTimeScale=1;
                int lifted=0;
                for(int i=active.Count-1;i>=0;i--){
                    var control=active[i];
                    object tag;
                    if(control.TimeScale>=1f || !impacts.TryGetValue(control,out tag))continue;
                    control.TimeScale=1;
                    lifted++;
                }
                if(!recovering && (shake || lifted>0)){
                    Debug.LogWarning("Threadbound recovering repeated boss hit stops in "+Readout.Room+
                        " controls="+lifted+" shake="+shake+" wipe="+wipe);
                    recovering=true;
                }
            }catch(Exception e){
                disabled=true;Debug.LogWarning("Threadbound combat clock unavailable: "+e.Message);
            }
        }
    }
}
