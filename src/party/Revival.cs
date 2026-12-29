using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Threadbound {
    // Only the last hit on an exploration cocoon uses this landing check.
    // Never move the cocoon, change a checkpoint, or modify a native death.
    static class Revival {
        const int Terrain=1<<8;
        static readonly Vector2[] trail=new Vector2[12];
        static int scene,used;
        static float dangerUntil,checkUntil;
        static Vector2 danger;
        static bool moved;
        static bool SameVisit(){
            int current=SceneManager.GetActiveScene().handle;
            if(scene==current)return true;
            scene=current;used=0;dangerUntil=checkUntil=-1;
            return false;
        }
        public static void Sample(State state){
            SameVisit();
            if(!Spectator.Active || !state.Safe || state.Engaged || Time.time<checkUntil)return;
            Vector2 p=HeroController.instance.transform.position;
            if(used>0 && (p-trail[0]).sqrMagnitude<1)return;
            if(used<trail.Length)used++;
            Array.Copy(trail,0,trail,1,used-1);trail[0]=p;
        }
        public static bool Contact(DamageHero d,HeroController hero){
            // Some moving spikes and pressure traps use ENEMY damage too.
            if(!d.isActiveAndEnabled || d.GetComponentInParent<HealthManager>()!=null ||
                d.gameObject.layer==12 || d.damageDealt<=0)return true;
            SameVisit();
            danger=hero.transform.position;dangerUntil=Time.time+2;
            if(!moved && Time.time<checkUntil && !Spectator.Watching && Relocate(hero,true))
                return false;
            return true;
        }
        public static void OnBreak(){
            SameVisit();
            moved=false;checkUntil=Time.time+2;
            Relocate(HeroController.instance,false);
        }
        static bool Hazard(Vector2 center,Vector2 size){
            foreach(var c in Physics2D.OverlapBoxAll(center,size+new Vector2(.55f,.4f),0)){
                var d=c.GetComponentInParent<DamageHero>();
                if(d!=null && d.isActiveAndEnabled && d.damageDealt>0 &&
                    (d.damagePropertyFlags & GlobalEnums.DamagePropertyFlags.Self)==0)return true;
            }
            return false;
        }
        static bool Solid(Vector2 center,Vector2 size){
            // Require floor under both feet, free headroom and no solid wall.
            foreach(var c in Physics2D.OverlapBoxAll(center,new Vector2(size.x+.12f,size.y-.12f),0,Terrain))
                if(!c.isTrigger)return false;
            for(int side=-1;side<=1;side+=2){
                var ray=center+new Vector2(side*size.x*.4f,.15f-size.y*.5f);
                var hit=Physics2D.Raycast(ray,Vector2.down,.34f,Terrain);
                if(!hit || hit.collider.isTrigger || hit.normal.y<.7f)return false;
            }
            return !Hazard(center,size);
        }
        static bool Relocate(HeroController h,bool immediate){
            var g=GameManager.instance;
            if(h==null || g==null || g.IsInSceneTransition || g.isPaused || h.cState.dead ||
                h.cState.hazardDeath || h.cState.hazardRespawning || !h.isHeroInPosition)return false;
            var body=h.GetComponent<Collider2D>();
            if(!body || !body.enabled)return false;
            Vector2 from=h.transform.position, center=body.bounds.center,size=body.bounds.size;
            if(size.y<.5f || !immediate && !(Time.time<dangerUntil && (from-danger).sqrMagnitude<4) &&
                !Hazard(center,size))return false;
            // Prefer a place this player actually stood. On a long stationary
            // attempt, try a short step left or right on the same platform.
            for(int i=0;i<used+8;i++){
                int j=i-used;
                var delta=i<used?trail[i]-from:Vector2.right*((j%2==0?1:-1)*(1.5f+j/2));
                if(delta.sqrMagnitude<2 || delta.sqrMagnitude>81 || Mathf.Abs(delta.y)>3)continue;
                if(Physics2D.Linecast(center,center+delta,Terrain) || !Solid(center+delta,size))continue;
                var rb=h.GetComponent<Rigidbody2D>();
                var point=from+delta;
                h.transform.position=new Vector3(point.x,point.y,h.transform.position.z);
                if(rb!=null){rb.position=point;rb.linearVelocity=Vector2.zero;}
                moved=true;dangerUntil=-1;
                Debug.Log("Threadbound moved revive to clear ground");return true;
            }
            return false;
        }
    }
}
