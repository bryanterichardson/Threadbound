using System;
using UnityEngine;
namespace Threadbound {
    static class CocoonJump {
        static float cooldown;
        // ESR already provides a needle-sized trigger. Keep it permeable to
        // walking players so it cannot block doorways, benches or narrow ledges.
        public static void OnContact(Component box,HitInstance hit){
            var h=HeroController.instance;
            if(h==null || box==null || hit.Source==null || hit.AttackType!=AttackTypes.Nail ||
                hit.RepresentingTool!=null || !hit.Source.transform.IsChildOf(h.transform) ||
                GameManager.instance.isPaused || Time.time<cooldown || Spectator.Watching)return;
            var s=h.cState;
            if(s==null || s.dead || s.transitioning || s.onGround || s.downSpikeBouncing ||
                !(s.downAttacking || s.downSpiking) || h.transform.position.y<box.transform.position.y)return;
            cooldown=Time.time+.14f;
            h.DownspikeBounce(false,null);
            Debug.Log("Threadbound cocoon rebound");
        }
    }
}
