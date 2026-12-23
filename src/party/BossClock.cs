using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using GlobalEnums;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Threadbound {
    // Combat hit stops use unscaled timers. Keep their owning coroutines alive
    // so callbacks and timeSlowedCount unwind in their original order.
    sealed class BossClock {
        static readonly FieldInfo instances=AccessTools.Field(typeof(TimeManager),"_timeControlInstances");
        int room=-1;
        bool won,disabled;
        float slow,normal;
        bool recovering;

        public void Observe(State s){
            if(s.BattleId==0 || s.Mode==Mode.Loading)return;
            int handle=SceneManager.GetActiveScene().handle;
            if(s.Engaged && !s.Ended)room=handle;
            if(room==handle && s.Ended)won=true;
        }

        void ClearDelay(){
            slow=normal=0;recovering=false;
        }

        public void Tick(bool connected){
            if(disabled || room==-1)return;
            if(!connected || SceneManager.GetActiveScene().handle!=room){
                room=-1;won=false;ClearDelay();return;
            }
            if(!won)return;
            var game=GameManager.instance;
            if(game==null || game.isPaused || (game.GameState!=GameState.PLAYING &&
               game.GameState!=GameState.EXITING_LEVEL) || TimeManager.TimeScale<.99f ||
               TimeManager.DebugTimeScale<.99f || TimeManager.PlatformBackgroundTimeScale<.99f){
                ClearDelay();return;
            }
            // Count many slow frames, never a single long asset load. Keep
            // recovery armed through short gaps between repeated impacts.
            float real=Math.Min(.1f,Time.unscaledDeltaTime);
            if(Time.timeScale>=.4f){
                normal+=real;
                if(normal>=.5f)ClearDelay();
                return;
            }
            normal=0;slow+=real;
            if(slow<3f)return;
            try{
                var active=instances==null?null:instances.GetValue(null) as List<TimeManager.TimeControlInstance>;
                if(active==null){disabled=true;return;}
                bool shake=TimeManager.CameraShakeTimeScale<=.05f;
                if(!shake && active.Count==0)return;
                if(!recovering){
                    Debug.LogWarning("Threadbound recovering repeated boss hit stops in "+Readout.Room+
                        " controls="+active.Count+" shake="+shake);
                    recovering=true;
                }
                // Only lift the temporary effect. Never change the base clock,
                // clear the game's modifier list, or force a scene to reload.
                if(shake)TimeManager.CameraShakeTimeScale=1;
                for(int i=active.Count-1;i>=0;i--){
                    var control=active[i];
                    if(control.TimeScale<1f)control.TimeScale=1;
                }
            }catch(Exception e){
                disabled=true;Debug.LogWarning("Threadbound combat clock unavailable: "+e.Message);
            }
        }
    }
}
