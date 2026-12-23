using System;
using UnityEngine;
using UnityEngine.SceneManagement;
namespace Threadbound {
    static class Readout {
        public static string Room {get{return SceneManager.GetActiveScene().name;}}
        public static State Sample(){
            var s=new State();
            var g=GameManager.instance;
            if(g==null || !g.IsGameplayScene() || g.IsInSceneTransition)return s;
            var p=PlayerData.instance;
            var h=HeroController.instance;
            if(p==null || h==null || h.cState==null || !h.isHeroInPosition)return s;
            s.Act=(byte)(p.blackThreadWorld?3:p.act2Started?2:1);
            s.Flags=(uint)((p.defeatedMossMother?1:0)|(p.hasDash?2:0)|(p.hasWalljump?4:0)|(p.hasDoubleJump?8:0)|
                (p.hasHarpoonDash?16:0)|(p.hasSuperJump?32:0)|(p.hasNeedolin?64:0)|(p.defeatedBellBeast?128:0)|
                (p.defeatedLace1?256:0)|(p.defeatedLastJudge?512:0)|(p.defeatedCogworkDancers?1024:0)|(p.hasBrolly?2048:0)|(p.hasNeedleThrow?4096:0));
            s.Hp=(byte)Math.Max(0,Math.Min(255,p.health+p.healthBlue));s.Max=(byte)p.CurrentMaxHealth;
            bool watching=Spectator.Watching;
            s.Mode=watching?Mode.Watching:h.cState.dead?Mode.Dead:p.atBench?Mode.Resting:
                g.isPaused || !h.CanInput()?Mode.Busy:Mode.Roaming;
            s.Safe=s.Mode==Mode.Roaming && h.cState.onGround && !h.cState.hazardDeath && !h.cState.hazardRespawning &&
                !h.cState.transitioning && !h.BlockSceneTransition && !g.IsMemoryScene() && !BossSceneController.IsBossScene;
            string gate=g.GetEntryGateName();
            s.Entrance=(Room==Party.Arena && gate==Party.Gate) ||
                (Room=="Bone_05" && (gate=="left1" || gate=="bot1")) ||
                (Room=="Mosstown_02" && (gate=="bot1" || gate=="right1"));
            FightSignals.Sample(s,p,h.transform.position,gate);
            // A confirmed wipe needs a live hero, not a valid teleport destination.
            // NPCs can hold input and block doorways indefinitely. A real level
            // change, cutscene or respawn still owns the hero until it finishes.
            s.RetryReady=(s.Mode==Mode.Busy || s.Mode==Mode.Roaming) && !s.Restricted &&
                g.GameState==GlobalEnums.GameState.PLAYING && !g.isPaused && !g.RespawningHero &&
                !g.IsLoadingSceneTransition && !h.cState.dead && !h.cState.transitioning &&
                !h.cState.hazardDeath && !h.cState.hazardRespawning && s.Hp>0;
            return s;
        }
    }
}
