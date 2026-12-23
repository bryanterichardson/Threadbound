using System;
using UnityEngine;
using GlobalEnums;

namespace Threadbound {
    // A player who opened their own menu holds a pause request. Mirrored
    // pauses never hold one, so a remote echo cannot keep the game paused.
    sealed class PartyPause {
        uint counter;
        public uint Request;
        bool mirrored,previous;
        float retry;
        public void Tick(Board b,float now){
            var g=GameManager.instance;
            if(g==null || g.IsInSceneTransition || !g.IsGameplayScene()){
                Request=0;previous=mirrored=false;return;
            }
            bool paused=g.isPaused;
            if(!paused){Request=0;mirrored=false;}
            if(paused && !previous && !mirrored){
                Request=++counter;
                retry=now+.5f;
            }
            previous=paused;
            bool forced=Request!=0 && b!=null && b.Dismissed==Request;
            bool remote=b!=null && b.Pauser!=ushort.MaxValue && b.Pauser!=b.Self;
            if(now<retry)return;
            if(paused && (forced || (mirrored && !remote))){
                if(g.GameState!=GameState.PAUSED || g.ui==null || g.ui.IsFadingMenu ||
                   g.ui.uiState!=UIState.PAUSED || g.ui.menuState!=MainMenuState.PAUSE_MENU)return;
                Toggle(g,now);
            }else if(!paused && remote && g.GameState==GameState.PLAYING){
                var s=Readout.Sample();
                if(s.Mode==Mode.Loading || s.Mode==Mode.Dead || s.Mode==Mode.Busy)return;
                Toggle(g,now);
                mirrored=g.isPaused;
            }
        }
        void Toggle(GameManager g,float now){
            // The native coroutine checks message boxes, hit-stop and interactions.
            retry=now+.55f;
            g.StartCoroutine(g.PauseGameToggle(false));
            previous=g.isPaused;
            if(!previous){mirrored=false;Request=0;}
        }
    }
}
